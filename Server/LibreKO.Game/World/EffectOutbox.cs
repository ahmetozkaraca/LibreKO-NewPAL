using System.Runtime.InteropServices;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;

namespace LibreKO.Game.World;

public readonly record struct EffectBudget(long Now, long Frequency, int BytesPerSecond, bool Congested)
{
    public bool Unlimited => BytesPerSecond == InterestSettings.NoByteBudget;
}

public sealed class EffectOutbox
{
    private const float StarvationRelief = 0.25f;
    private const int SourceShift = 32;

    private readonly Lock _sync = new();
    private readonly List<Pending> _pending = [];
    private readonly HashSet<long> _openCasts = [];
    private readonly HashSet<long> _pendingCasts = [];
    private readonly Dictionary<int, int> _starved = [];
    private readonly List<Pending> _ranked = [];
    private readonly Dictionary<long, int> _castingAt = [];
    private readonly List<EffectRecord> _admitted = [];
    private double _tokens;
    private long _refilledAt;
    private bool _refilled;

    private enum Verdict : byte
    {
        Ranked,
        Exempt,
        Dropped,
    }

    private struct Pending(EffectRecord record, EventTier tier, int sequence)
    {
        public readonly EffectRecord Record = record;
        public readonly EventTier Tier = tier;
        public readonly int Sequence = sequence;
        public Verdict Verdict;
        public bool Admitted;
        public float Score;
    }

    public void Add(in EffectRecord record, EventTier tier)
    {
        using var scope = _sync.EnterScope();
        _pending.Add(new Pending(record, tier, _pending.Count));
        if (IsCasting(record))
        {
            _openCasts.Add(CastKey(record));
            _pendingCasts.Add(CastKey(record));
        }
    }

    public bool Holds(in EffectRecord record)
    {
        using var scope = _sync.EnterScope();
        return IsTerminator(record) && _pendingCasts.Contains(CastKey(record));
    }

    public bool Closes(in EffectRecord record)
    {
        using var scope = _sync.EnterScope();
        return IsTerminator(record) && _openCasts.Contains(CastKey(record));
    }

    public void Forget(int sourceId)
    {
        using var scope = _sync.EnterScope();
        _starved.Remove(sourceId);
        _openCasts.RemoveWhere(key => (int)(key >> SourceShift) == sourceId);
    }

    public bool AdmitImmediate(in EffectRecord record)
    {
        using var scope = _sync.EnterScope();
        if (IsAbort(record) && !_openCasts.Contains(CastKey(record)))
            return false;

        Track(record);
        return true;
    }

    public void Flush(in EffectBudget budget, Action<Packet> send)
    {
        using var scope = _sync.EnterScope();
        if (_pending.Count == 0)
            return;

        Refill(budget);
        Classify();
        Rank(budget);
        Emit(send);
        _pending.Clear();
        _pendingCasts.Clear();
    }

    private void Refill(in EffectBudget budget)
    {
        if (budget.Unlimited)
            return;

        var elapsed = _refilled ? (budget.Now - _refilledAt) / (double)budget.Frequency : 1.0;
        _tokens = Math.Min(budget.BytesPerSecond, _tokens + elapsed * budget.BytesPerSecond);
        _refilledAt = budget.Now;
        _refilled = true;
    }

    private void Classify()
    {
        _castingAt.Clear();
        var pending = CollectionsMarshal.AsSpan(_pending);
        for (var index = 0; index < pending.Length; index++)
        {
            ref var entry = ref pending[index];
            entry.Verdict = entry.Tier <= EventTier.Party ? Verdict.Exempt : Verdict.Ranked;
            if (entry.Record.Kind != EffectRecordKind.Magic)
                continue;

            var key = CastKey(entry.Record);
            switch ((MagicProcessOpcode)entry.Record.Sub)
            {
                case MagicProcessOpcode.Casting:
                    _castingAt[key] = index;
                    break;
                case MagicProcessOpcode.Fail or MagicProcessOpcode.Cancel:
                    if (_castingAt.Remove(key, out var failed))
                    {
                        pending[failed].Verdict = Verdict.Dropped;
                        entry.Verdict = Verdict.Dropped;
                    }
                    else
                        entry.Verdict = _openCasts.Contains(key) ? Verdict.Exempt : Verdict.Dropped;
                    break;
                case MagicProcessOpcode.Flying or MagicProcessOpcode.Effecting:
                    if (_castingAt.Remove(key, out var released))
                        pending[released].Verdict = Verdict.Dropped;
                    else if (_openCasts.Contains(key))
                        entry.Verdict = Verdict.Exempt;
                    break;
            }
        }
    }

    private void Rank(in EffectBudget budget)
    {
        _ranked.Clear();
        var pending = CollectionsMarshal.AsSpan(_pending);
        for (var index = 0; index < pending.Length; index++)
        {
            ref var entry = ref pending[index];
            switch (entry.Verdict)
            {
                case Verdict.Exempt:
                    entry.Admitted = true;
                    Spend(budget, entry.Record);
                    break;
                case Verdict.Ranked when !budget.Congested:
                    _starved.TryGetValue(entry.Record.SourceId, out var starved);
                    entry.Score = (float)entry.Tier - StarvationRelief * starved;
                    _ranked.Add(entry);
                    break;
            }
        }

        _ranked.Sort(static (a, b) => a.Score != b.Score ? a.Score.CompareTo(b.Score) : a.Sequence.CompareTo(b.Sequence));
        foreach (var candidate in _ranked)
        {
            var cost = EffectBatchPacketWriter.SizeOf(candidate.Record);
            if (!budget.Unlimited && _tokens < cost)
                continue;

            pending[candidate.Sequence].Admitted = true;
            Spend(budget, candidate.Record);
        }
    }

    private void Emit(Action<Packet> send)
    {
        _admitted.Clear();
        var bytes = 0;
        foreach (var entry in _pending)
        {
            Track(entry.Record);

            if (!entry.Admitted)
            {
                if (entry.Verdict == Verdict.Ranked)
                    _starved[entry.Record.SourceId] = _starved.GetValueOrDefault(entry.Record.SourceId) + 1;
                continue;
            }

            _starved.Remove(entry.Record.SourceId);
            var size = EffectBatchPacketWriter.SizeOf(entry.Record);
            if (bytes + size > EffectBatchPacketWriter.MaxBatchBytes && _admitted.Count > 0)
            {
                send(EffectBatchPacketWriter.Batch(CollectionsMarshal.AsSpan(_admitted)));
                _admitted.Clear();
                bytes = 0;
            }

            _admitted.Add(entry.Record);
            bytes += size;
        }

        if (_admitted.Count > 0)
            send(EffectBatchPacketWriter.Batch(CollectionsMarshal.AsSpan(_admitted)));
    }

    private void Spend(in EffectBudget budget, in EffectRecord record)
    {
        if (!budget.Unlimited)
            _tokens -= EffectBatchPacketWriter.SizeOf(record);
    }

    private void Track(in EffectRecord record)
    {
        if (IsCasting(record))
            _openCasts.Add(CastKey(record));
        else if (IsTerminator(record))
            _openCasts.Remove(CastKey(record));
    }

    private static bool IsCasting(in EffectRecord record) =>
        record.Kind == EffectRecordKind.Magic && (MagicProcessOpcode)record.Sub == MagicProcessOpcode.Casting;

    private static bool IsTerminator(in EffectRecord record) =>
        record.Kind == EffectRecordKind.Magic
        && (MagicProcessOpcode)record.Sub is MagicProcessOpcode.Fail or MagicProcessOpcode.Cancel
            or MagicProcessOpcode.Flying or MagicProcessOpcode.Effecting;

    private static bool IsAbort(in EffectRecord record) =>
        record.Kind == EffectRecordKind.Magic
        && (MagicProcessOpcode)record.Sub is MagicProcessOpcode.Fail or MagicProcessOpcode.Cancel;

    private static long CastKey(in EffectRecord record) => ((long)record.SourceId << SourceShift) | (uint)record.SkillId;
}
