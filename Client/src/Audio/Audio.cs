using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class Audio : Node
{
    public const string BusMusic = "Music";
    public const string BusSfx = "Sfx";
    public const string BusUi = "Ui";
    public const string BusVoice = "Voice";
    public const string BusMaster = "Master";

    public const float MaxAudible = 60f;
    private const float UnitSize = 7f;
    private const int Pool3D = 48;
    private const int Pool2D = 12;
    private const float BgmFade = 2.0f;
    private const double FinishGrace = 0.25;
    private const double UnknownLength = 5.0;
    private const int FileSound = -1;
    private static readonly StringName UiClickMeta = "uiclick";

    public static Audio? I { get; private set; }

    private readonly Dictionary<string, AudioStream> _streams = new();
    private readonly LoadingCache<AudioStream> _oneShots = new();
    private readonly List<string> _settled = new();
    private readonly PendingPlays<QueuedSound> _pending = new();
    private readonly List<QueuedSound> _replay = new();
    private readonly SoundAdmission _admission = new();
    private readonly VoiceSlots _slots3 = new();
    private readonly List<AudioStream?> _streams3 = new();
    private readonly VoiceSlots _slots2 = new();
    private readonly List<AudioStream?> _streams2 = new();
    private readonly List<StringName?> _buses2 = new();
    private readonly Dictionary<AudioStream, double> _lengths = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly List<AudioStreamPlayer3D> _pool3 = new();
    private readonly List<AudioStreamPlayer> _pool2 = new();
    private AudioStreamPlayer _bgmA = null!;
    private AudioStreamPlayer _bgmB = null!;
    private AudioStreamPlayer _ambience = null!;
    private int _ambienceId;
    private bool _bgmUseA;
    private string _bgmFile = "";
    private float _fade;
    private Node3D? _listener;
    private Vector3 _listenerPos;
    private bool _hasListener;

    public string PlayingBgm => _bgmFile;

    public override void _Ready()
    {
        I = this;
        ProcessMode = ProcessModeEnum.Always;
        EnsureBuses();
        SoundCatalog.EnsureLoaded();

        _bgmA = NewBgmPlayer("BgmA");
        _bgmB = NewBgmPlayer("BgmB");
        _ambience = new AudioStreamPlayer { Name = "Ambience", Bus = BusSfx };
        AddChild(_ambience);
        ApplyVolumes();
        Config.AudioChanged += ApplyVolumes;
        foreach (int soundId in Sfx.Common) Preload(soundId);
    }

    public override void _ExitTree()
    {
        Config.AudioChanged -= ApplyVolumes;
        if (I == this) I = null;
    }

    public static void HookButton(BaseButton b)
    {
        if (b.HasMeta(UiClickMeta)) return;
        b.SetMeta(UiClickMeta, true);
        b.Pressed += () => PlayUi(b is CheckBox or CheckButton ? Sfx.CheckboxClick : Sfx.UiButton);
    }

    public static void ApplyVolumes()
    {
        SetBus(BusMaster, Config.MasterVolume, Config.AudioMuted || !Config.AudioEnabled);
        SetBus(BusMusic, Config.MusicVolume, false);
        SetBus(BusSfx, Config.SfxVolume, false);
        SetBus(BusUi, Config.UiVolume, false);
        SetBus(BusVoice, Config.VoiceVolume, false);
    }

    public static void PreviewVolume(string bus, float linear) =>
        SetBus(bus, linear, bus == BusMaster && (Config.AudioMuted || !Config.AudioEnabled));

    public static void SetListener(Node3D? node) { if (I != null) I._listener = node; }

    public static void Play(int soundId, Vector3 pos)
    {
        if (Perf.SkipAudio) return;
        if (I == null || !Config.AudioEnabled) return;
        if (!SoundCatalog.TryGet(soundId, out var e)) return;
        if (e.Type == SoundCatalog.Kind.Stream) { Bgm(soundId); return; }
        if (e.Type == SoundCatalog.Kind.TwoD) { I.Play2DInternal(soundId, e, Buses.Sfx); return; }
        I.Play3DInternal(soundId, e, pos);
    }

    public static void PlayUi(int soundId)
    {
        if (I == null || !Config.AudioEnabled) return;
        if (SoundCatalog.TryGet(soundId, out var e)) I.Play2DInternal(soundId, e, Buses.Ui);
    }

    public static void PlayUiFile(string file)
    {
        if (I == null || !Config.AudioEnabled) return;
        I.Play2DFile(file, Buses.Ui);
    }

    public static void PlayVoice(int soundId)
    {
        if (I == null || !Config.AudioEnabled) return;
        if (SoundCatalog.TryGet(soundId, out var e)) I.Play2DInternal(soundId, e, Buses.Voice);
    }

    public static void Preload(int soundId)
    {
        if (I == null || !SoundCatalog.TryGet(soundId, out var e) || e.Type == SoundCatalog.Kind.Stream) return;
        if (I._oneShots.State(e.File, out _) == LoadState.Missing) I.RequestOneShot(e.File);
    }

    public static void PlayAt(int soundId, Node3D? node)
    {
        if (Perf.SkipAudio) return;
        if (node != null && GodotObject.IsInstanceValid(node)) Play(soundId, node.GlobalPosition);
    }

    public static void Bgm(int soundId)
    {
        if (I == null) return;
        if (soundId == 0) { StopBgm(); return; }
        if (SoundCatalog.TryGet(soundId, out var e)) I.StartBgm(e.File);
    }

    public static void BgmFile(string file)
    {
        if (I == null) return;
        I.StartBgm(file);
    }

    public static void StopBgm()
    {
        if (I == null) return;
        I._bgmFile = "";
        I._fade = 0f;
        I._bgmA.Stop();
        I._bgmB.Stop();
    }

    public static void Ambience(int soundId)
    {
        if (I == null || I._ambienceId == soundId) return;
        I._ambienceId = soundId;
        if (soundId == 0) { I._ambience.Stop(); return; }
        if (!SoundCatalog.TryGet(soundId, out var e)) { I._ambience.Stop(); return; }
        var stream = I.LoopStream(e.File);
        if (stream == null) { I._ambience.Stop(); return; }
        I._ambience.Stream = stream;
        I._ambience.VolumeDb = e.GainDb;
        I._ambience.Play();
    }

    public static AudioStreamPlayer3D? Loop(int soundId, Node3D parent)
    {
        if (I == null) return null;
        if (!SoundCatalog.TryGet(soundId, out var e)) return null;
        var stream = I.LoopStream(e.File);
        if (stream == null) return null;
        var p = new AudioStreamPlayer3D
        {
            Stream = stream,
            Bus = Buses.Sfx,
            VolumeDb = e.GainDb,
            MaxDistance = MaxAudible,
            UnitSize = UnitSize,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
        };
        parent.AddChild(p);
        p.Play();
        return p;
    }

    public override void _Process(double delta)
    {
        using var scope = Perf.Measure(Perf.Section.AudioFrame);
        _admission.BeginFrame();
        PollOneShots();
        _hasListener = _listener != null && GodotObject.IsInstanceValid(_listener);
        if (_hasListener) _listenerPos = _listener!.GlobalPosition;
        if (_bgmFile.Length == 0 && _fade <= 0f) return;
        float dt = (float)delta;
        var rising = _bgmUseA ? _bgmA : _bgmB;
        var falling = _bgmUseA ? _bgmB : _bgmA;

        if (_fade < 1f)
        {
            _fade = Mathf.Min(1f, _fade + dt / BgmFade);
            rising.VolumeDb = Mathf.LinearToDb(_fade);
            if (falling.Playing)
            {
                float v = 1f - _fade;
                if (v <= 0.001f) falling.Stop();
                else falling.VolumeDb = Mathf.LinearToDb(v);
            }
        }
    }

    private void StartBgm(string file)
    {
        if (file == _bgmFile) return;
        var stream = LoopStream(file);
        if (stream == null) return;

        _bgmFile = file;
        _bgmUseA = !_bgmUseA;
        var rising = _bgmUseA ? _bgmA : _bgmB;
        rising.Stream = stream;
        rising.VolumeDb = Mathf.LinearToDb(0.001f);
        rising.Play();
        _fade = 0f;
    }

    private void Play3DInternal(int soundId, SoundCatalog.Entry e, Vector3 pos)
    {
        if (_hasListener && _listenerPos.DistanceSquaredTo(pos) > MaxAudible * MaxAudible) return;
        double now = _clock.Elapsed.TotalSeconds;
        var stream = OneShot(e.File, new QueuedSound(soundId, pos, null), now);
        if (stream == null || !_admission.Admit(soundId, e.Instances, now)) return;
        int slot = Take3D(now);
        if (slot < 0) { _admission.Release(soundId); return; }
        var p = _pool3[slot];
        if (_streams3[slot] != stream)
        {
            _streams3[slot] = stream;
            p.Stream = stream;
        }
        p.VolumeDb = e.GainDb;
        p.GlobalPosition = pos;
        _slots3.Occupy(slot, soundId, now + LengthOf(stream) + FinishGrace);
        p.Play();
    }

    private void Play2DInternal(int soundId, SoundCatalog.Entry e, StringName bus)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var stream = OneShot(e.File, new QueuedSound(soundId, Vector3.Zero, bus), now);
        if (stream == null || !_admission.Admit(soundId, e.Instances, now)) return;
        int slot = Take2D(now);
        if (slot < 0) { _admission.Release(soundId); return; }
        var p = _pool2[slot];
        if (_streams2[slot] != stream)
        {
            _streams2[slot] = stream;
            p.Stream = stream;
        }
        if (_buses2[slot] != bus)
        {
            _buses2[slot] = bus;
            p.Bus = bus;
        }
        p.VolumeDb = e.GainDb;
        _slots2.Occupy(slot, soundId, now + LengthOf(stream) + FinishGrace);
        p.Play();
    }

    private void Play2DFile(string file, StringName bus)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var stream = FileNow(file);
        if (stream == null) return;
        int slot = Take2D(now);
        if (slot < 0) return;
        var p = _pool2[slot];
        if (_streams2[slot] != stream)
        {
            _streams2[slot] = stream;
            p.Stream = stream;
        }
        if (_buses2[slot] != bus)
        {
            _buses2[slot] = bus;
            p.Bus = bus;
        }
        p.VolumeDb = 0f;
        _slots2.Occupy(slot, FileSound, now + LengthOf(stream) + FinishGrace);
        p.Play();
    }

    private double LengthOf(AudioStream stream)
    {
        if (_lengths.TryGetValue(stream, out double length)) return length;
        length = stream.GetLength();
        if (length <= 0) length = UnknownLength;
        _lengths[stream] = length;
        return length;
    }

    private int Take3D(double now)
    {
        int free = _slots3.Take(now, _admission);
        if (free >= 0 || _pool3.Count >= Pool3D) return free;
        var np = new AudioStreamPlayer3D
        {
            Bus = Buses.Sfx,
            MaxDistance = MaxAudible,
            UnitSize = UnitSize,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
        };
        AddChild(np);
        int slot = _slots3.Add();
        np.Finished += () => _admission.Release(_slots3.Free(slot));
        _pool3.Add(np);
        _streams3.Add(null);
        return slot;
    }

    private int Take2D(double now)
    {
        int free = _slots2.Take(now, _admission);
        if (free >= 0 || _pool2.Count >= Pool2D) return free;
        var np = new AudioStreamPlayer { Bus = BusUi };
        AddChild(np);
        int slot = _slots2.Add();
        np.Finished += () => _admission.Release(_slots2.Free(slot));
        _pool2.Add(np);
        _streams2.Add(null);
        _buses2.Add(Buses.Ui);
        return slot;
    }

    private AudioStream? LoopStream(string file)
    {
        if (_streams.TryGetValue(file, out var cached)) return cached;

        string path = SoundCatalog.Dir + file;
        var s = LoadNow(path);
        if (s != null)
        {
            s = (AudioStream)s.Duplicate();
            if (s is AudioStreamOggVorbis ogg) ogg.Loop = true;
        }
        _streams[file] = s!;
        return s;
    }

    private AudioStream? OneShot(string file, QueuedSound play, double now)
    {
        var state = _oneShots.State(file, out var ready);
        if (state == LoadState.Missing)
        {
            RequestOneShot(file);
            state = _oneShots.State(file, out ready);
        }
        if (state == LoadState.Loading) _pending.Add(file, play, now);
        return ready;
    }

    private AudioStream? FileNow(string file)
    {
        var state = _oneShots.State(file, out var ready);
        if (state != LoadState.Missing) return ready;
        ready = LoadNow(SoundCatalog.Dir + file);
        _oneShots.Finish(file, ready);
        return ready;
    }

    private void RequestOneShot(string file)
    {
        if (!_oneShots.Begin(file)) return;
        string path = SoundCatalog.Dir + file;
        if (ResourceLoader.Exists(path) && ResourceLoader.LoadThreadedRequest(path) == Error.Ok) return;
        _oneShots.Finish(file, LoadNow(path));
    }

    private void PollOneShots()
    {
        if (_oneShots.Loading.Count == 0) return;
        double now = _clock.Elapsed.TotalSeconds;
        _settled.Clear();
        foreach (var file in _oneShots.Loading)
            if (ResourceLoader.LoadThreadedGetStatus(SoundCatalog.Dir + file) != ResourceLoader.ThreadLoadStatus.InProgress)
                _settled.Add(file);
        foreach (var file in _settled)
        {
            string path = SoundCatalog.Dir + file;
            var stream = ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.Loaded
                ? ResourceLoader.LoadThreadedGet(path) as AudioStream
                : null;
            if (stream == null) GD.PushWarning($"[sound] cannot load {path}");
            _oneShots.Finish(file, stream);
            _replay.Clear();
            _pending.Take(file, now, _replay);
            if (stream != null) Replay();
        }
    }

    private void Replay()
    {
        foreach (var play in _replay)
        {
            if (!SoundCatalog.TryGet(play.SoundId, out var e)) continue;
            if (play.Bus == null) Play3DInternal(play.SoundId, e, play.Position);
            else Play2DInternal(play.SoundId, e, play.Bus);
        }
        _replay.Clear();
    }

    private readonly record struct QueuedSound(int SoundId, Vector3 Position, StringName? Bus);

    private static AudioStream? LoadNow(string path)
    {
        AudioStream? s = ResourceLoader.Exists(path) ? ResourceLoader.Load<AudioStream>(path) : null;
        if (s == null && Godot.FileAccess.FileExists(path)) s = AudioStreamOggVorbis.LoadFromFile(path);
        if (s == null) GD.PushWarning($"[sound] cannot load {path}");
        return s;
    }

    private static class Buses
    {
        public static readonly StringName Sfx = BusSfx;
        public static readonly StringName Ui = BusUi;
        public static readonly StringName Voice = BusVoice;
    }

    private AudioStreamPlayer NewBgmPlayer(string name)
    {
        var p = new AudioStreamPlayer { Name = name, Bus = BusMusic, VolumeDb = -80f };
        AddChild(p);
        return p;
    }

    private static void EnsureBuses()
    {
        foreach (var name in new[] { BusMusic, BusSfx, BusUi, BusVoice })
        {
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            int idx = AudioServer.BusCount;
            AudioServer.AddBus(idx);
            AudioServer.SetBusName(idx, name);
            AudioServer.SetBusSend(idx, BusMaster);
        }
    }

    private static void SetBus(string name, float linear, bool mute)
    {
        int idx = AudioServer.GetBusIndex(name);
        if (idx < 0) return;
        AudioServer.SetBusMute(idx, mute);
        AudioServer.SetBusVolumeDb(idx, linear <= 0.0005f ? -80f : Mathf.LinearToDb(Mathf.Clamp(linear, 0f, 1f)));
    }
}
