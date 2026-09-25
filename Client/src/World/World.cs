using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World : Node3D, IWorldContext
{
    private int _myId;
    private int _zone;
    private bool _worldReady;

    internal ChatSystem Chat { get; private set; } = null!;
    internal FloaterSystem Floaters { get; private set; } = null!;

    Node3D IWorldContext.Root => this;
    int IWorldContext.SelfCharId => _myId;
    Node3D? IWorldContext.BodyOf(int charId) =>
        charId == _myId ? _self : _ents.TryGetValue(charId, out var e) ? FollowedBody(e) : null;
    float IWorldContext.HeadHeight(int charId) => HeadHeightOf(charId);
    double IWorldContext.Now => Now();

    private bool Alive => IsInstanceValid(this) && !IsQueuedForDeletion();

    public override void _Ready()
    {
        FrameClock.Release();
        BuildFramePlan();
        _ = Diag.Guard("world-load", LoadWorld);
    }

    private double _loadStartedAt;
    private const float LoadPrepare = 0.04f;
    private const float LoadTerrain = 0.15f;
    private const float LoadObjects = 0.45f;
    private const float LoadCharacter = 0.70f;
    private const float LoadEnter = 0.92f;
    private const float LoadServerTime = 0.96f;
    private const float LoadDone = 1.0f;
    private const double ServerTimeWait = 2.5;
    private const float SelfScale = 1f;
    private const float DefaultCapsuleOffsetY = 0.85f;
    private static readonly Color SelfFallbackColor = new(1f, 0.82f, 0.3f);

    private async System.Threading.Tasks.Task LoadWorld()
    {
        Ui.MenuScale(false);
        _entities = GetNode<Node3D>("Entities");
        _camera = GetNode<Camera3D>("Camera");

        var info = Net.I.LastEnter;
        _myId = info.CharId;
        _zone = info.Zone;
        _myKoX = info.X; _myKoZ = info.Z; _myKoY = info.Y;
        _isGm = info.Authority == 0;
        _collisionsOff = _isGm;

        _loadStartedAt = Now();
        BuildLoading();
        if (!await LoadStep("Preparing…", LoadPrepare, "Lighting and sky")) return;

        BuildEnvironment();
        CrowdInit();
        Config.ApplyGraphicsToViewport();
        Cape.Enabled = Config.Capes;
        Config.GraphicsChanged += OnGraphicsChanged;
        Config.EffectsChanged += CullMapFx;
        KeyBinds.Changed += BuildHotkeys;

        string zoneLabel = $"Zone {info.Zone}";
        foreach (var z in ZoneCatalog.All) if (z.Id == info.Zone) { zoneLabel = $"{z.Name} (zone {z.Id})"; break; }
        if (!await LoadStep("Loading terrain…", LoadTerrain, zoneLabel)) return;

        Water.WarmNormals();
        _terrain = new Terrain { Name = "Terrain" };
        AddChild(_terrain);
        var ground = GetNodeOrNull<MeshInstance3D>("Ground");
        bool hasTerrain = await _terrain.BuildAsync(info.Zone);
        if (!Alive) return;
        if (hasTerrain) { ground?.QueueFree(); _grid = _terrain.Grid; }
        else { _terrain = null; if (ground != null) ground.Position = Coord.ToGodot(info.X, 0, info.Z); }
        ApplyCameraRange();
        AddChild(new DynamicResolution { Name = "DynamicResolution" });
        FxBillboard.GroundHeight = hasTerrain ? FxGroundHeight : null;
        if (!await LoadStep("Loading world objects…", LoadObjects,
            hasTerrain ? "Objects · collision · water · map FX" : "Flat placeholder (zone not baked)")) return;

        if (hasTerrain)
        {
            await BuildObjects();

            if (!Alive) return;
            BuildObjectCollision();
            RegroundEntities();
            BuildWater();
            BuildFxPlacements();
            WarmRoleFx();
        }
        if (!await LoadStep("Loading character…", LoadCharacter,
            $"{(info.Name.Length > 0 ? info.Name : "You")} · Lv {Sheet.Level} · {ClassName(info.Class)}")) return;

        string selfName = info.Name.Length > 0 ? info.Name : "You";
        PackedScene? selfScene = ResolvePlayerScene(info.Race);
        Node3D selfVisual;
        if (selfScene != null)
        {
            (selfVisual, _selfAnim) = MakeAnimatedEntity(selfScene, selfName, SelfScale);
            _selfFlinch = Flinch.Attach(selfVisual);
            CaptureSelfDefaults(selfVisual);
            GraftEquipment(selfVisual, info.Race, info.Face, info.Gear, info.Hair, Net.I.HelmetHidden);
        }
        else
        {
            selfVisual = MakeEntity(SelfFallbackColor, selfName);
            selfVisual.Position = new Vector3(0, CapsuleHalf, 0);
        }
        _selfLift = 0f;
        _selfBody = MakePlayerBody(selfVisual);
        _self = _selfBody;
        ApplyCollisionPolicy();
        var selfCs = FindFirst<CollisionShape3D>(_selfBody);
        _selfCapsule = selfCs?.Shape as CapsuleShape3D;
        _selfCapsuleOffsetY = selfCs?.Position.Y ?? DefaultCapsuleOffsetY;
        _self.Position = GroundPos(info.X, info.Z, info.Y, _selfLift);
        _lastFreePos = _self.Position;
        _entities.AddChild(_self);
        if (selfScene != null)
        {
            AttachWeapons(_self, info.Gear);
            AttachClanGauntlet(_self, info.Race, _myClan.InClan ? _myClan.Grade : 0);
            _selfWingAnims = AttachWings(_self, info.Gear, info.Race, _zone);
            System.Array.Clear(_selfWingClips);
            AttachHandFx(_self, info.Gear, info.Race, _zone);
        }
        _selfVisual = selfVisual;
        ApplySelfShadows();
        DressSelfCape();
        _selfStandingVisualTransform = selfVisual.Transform;

        if (!await LoadStep("Entering world…", LoadEnter, "Spawning nearby players & monsters")) return;

        Net.I.EntitySpawnEvent += OnSpawn;
        Net.I.EntityMoveEvent += OnMove;
        Net.I.EntityRotateEvent += OnRotate;
        Net.I.EntityOutEvent += OnOut;
        Net.I.EntityHpEvent += OnEntityHp;
        Net.I.EntityHpSyncEvent += OnEntityHpSync;
        Net.I.AttackEvent += OnAttack;
        Net.I.MagicEvent += OnMagic;
        Net.I.BuffExpiredEvent += OnBuffExpired;
        Net.I.DeadEvent += OnDead;
        Net.I.SelfHpEvent += OnSelfHp;
        Net.I.SelfMpEvent += OnSelfMp;
        Net.I.RegeneEvent += OnRegene;
        Net.I.LookChangeEvent += OnLookChange;

        Net.I.ReplayKnownEntities(OnSpawn);

        BuildFacets();
        BuildEscapeStack();
        BuildHotkeys();
        ApplyHudTheme();

        if (_selfAnim != null) { PlayClipOn(_selfAnim, ref _selfClip, "idle"); _selfAnim.Advance(0.0); }
        _worldReady = true;
        if (Net.I.ConsumeZoneChange()) Net.I.SendZoneEnterAck();
        else Net.I.SendReady();

        if (!await LoadStep("Syncing server time…", LoadServerTime, $"{_ents.Count} entities nearby")) return;
        await WaitForServerEnvironment(ServerTimeWait);

        if (!Alive) return;

        if (!await LoadStep("Ready", LoadDone, "Welcome to LibreKO")) return;
        HideLoading();

    }

    private async System.Threading.Tasks.Task WaitForServerEnvironment(double timeoutSec)
    {
        double waited = 0.0;
        while (Net.I.LastTime is null && waited < timeoutSec)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Alive) return;
            waited += GetProcessDeltaTime();
        }
        if (Net.I.LastTime is { } t) OnServerTime(t.Hour, t.Minute);
    }

    public override void _Input(InputEvent ev)
    {
        if (!_worldReady || Net.I.ReconnectBlocking) return;
        if (ev is InputEventMouseButton
            {
                Pressed: true,
                ButtonIndex: MouseButton.Left,
            } leftPress)
        {
            _autoMoveForward = false;
            FocusWhisperAt(leftPress.Position);
        }

        if (ev is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (_hudEditMode)
            {
                if (k.Keycode == Key.Escape)
                {
                    SetHudEditMode(false);
                    GetViewport().SetInputAsHandled();
                }
                return;
            }
            if (Chat.IsActive)
            {
                if (k.Keycode == Key.Escape) { Chat.Close(); GetViewport().SetInputAsHandled(); }
                return;
            }
            if (_buyAmountShown && k.Keycode is Key.Escape or Key.Enter or Key.KpEnter)
            {
                if (k.Keycode == Key.Escape) CloseBuyAmount(); else ConfirmBuyAmount();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (k.Keycode == Key.Escape && TryMinimizeFocusedWhisper())
            { GetViewport().SetInputAsHandled(); return; }
            if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit or SpinBox) return;
            if (k.Keycode is Key.Enter or Key.KpEnter) { Chat.Open(); GetViewport().SetInputAsHandled(); return; }
            NoteMoveKey(k);
            if (_hotkeys.TryGetValue(KeyChord.From(k), out var press))
            { press(); GetViewport().SetInputAsHandled(); return; }
            if (k.Keycode == Key.Escape)
            { HandleEscape(); GetViewport().SetInputAsHandled(); }
        }
    }

    public override void _UnhandledInput(InputEvent ev)
    {
        if (ev is InputEventJoypadButton { Pressed: true } jb)
        {
            if (_padHotkeys.TryGetValue(new PadChord(jb.ButtonIndex, KeyBinds.ActiveMod()), out var padPress))
            { padPress(); GetViewport().SetInputAsHandled(); }
            return;
        }
        if (ev is InputEventMouseButton mb)
        {
            bool overUi = GetViewport().GuiGetHoveredControl() != null;
            float maxDist = _infoShown ? CameraBoom.InfoMaxDist : CameraBoom.MaxDist;
            bool wheel = mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown;
            if (mb.Pressed && wheel && !overUi)
                _camDist = CameraBoom.Zoom(_camDist, mb.ButtonIndex == MouseButton.WheelUp, maxDist);
            else if (HandleProfilePointer(mb, overUi)) return;
        }
        else if (ev is InputEventMouseMotion mm)
            HandleProfilePointer(mm, GetViewport().GuiGetHoveredControl() != null);
    }

    private readonly FramePlan _framePlan = new();
    private double _frameDelta;
    private double _frameNow;
    private Vector3 _frameSelfPos;
    private Transform3D _frameCamera;

    private void BuildFramePlan()
    {
        _framePlan
            .Add(FramePhase.Input, () => { if (!Net.I.ReconnectBlocking) UpdateHeldMoveTarget(_frameDelta); })
            .Add(FramePhase.Input, TickPadTriggers)
            .Add(FramePhase.Motor, () => { if (!Net.I.ReconnectBlocking) HandleInput(_frameDelta); })
            .Add(FramePhase.Motor, SelfLocomotionTick)
            .Add(FramePhase.Motor, CombatStanceTick)
            .Add(FramePhase.Motor, ApplySelfAnimSpeed)
            .Add(FramePhase.Camera, () => UpdateCamera(_frameDelta))
            .Add(FramePhase.Camera, CaptureFrameView)
            .Add(FramePhase.Entities, ProcessSpawnQueue)
            .Add(FramePhase.Entities, () => StealthTick(_frameSelfPos))
            .Add(FramePhase.Entities, () => TickEntities(
                (float)_frameDelta, _frameNow, _frameSelfPos, _frameCamera.Origin, -_frameCamera.Basis.Z))
            .Add(FramePhase.Entities, () => CapeBudgetTick(_frameDelta, _frameCamera.Origin))
            .Add(FramePhase.Entities, () => WingTick(_frameNow))
            .Add(FramePhase.Entities, AudioFootstepTick)
            .Add(FramePhase.Entities, () => CombatTick(_frameNow))
            .Add(FramePhase.Entities, () => AreaCastTick(_frameDelta, _frameNow))
            .Add(FramePhase.Entities, CastMoveCancelTick)
            .Add(FramePhase.Entities, () => LootTick(_frameNow))
            .Add(FramePhase.Entities, () => GatherTick(_frameNow))
            .Add(FramePhase.Entities, () => NpcTick(_frameDelta))
            .Add(FramePhase.Entities, PvpTick)
            .Add(FramePhase.Entities, MapInteractablesTick)
            .Add(FramePhase.Entities, () => PieceChangeTick(_frameDelta))
            .Add(FramePhase.Entities, () => KoTextureAnim.Tick(_frameDelta))
            .Add(FramePhase.Entities, () => UpdateSky(_frameDelta, _frameCamera.Origin))
            .Add(FramePhase.Entities, () => MapFxCullTick(_frameDelta))
            .Add(FramePhase.Screen, StallSignTick)
            .Add(FramePhase.Screen, UpdateSelectionRing)
            .Add(FramePhase.Screen, () => TargetHpPollTick(_frameNow))
            .Add(FramePhase.Screen, DriveSelfPlate)
            .Add(FramePhase.Screen, UpdateTargetHud)
            .Add(FramePhase.Screen, UpdateInfoPanel)
            .Add(FramePhase.Screen, () => Chat.TickBubbles(_frameNow))
            .Add(FramePhase.Screen, () => Floaters?.Tick(_frameNow))
            .Add(FramePhase.Screen, () => CursorTick(_frameDelta))
            .Add(FramePhase.Screen, () => TickQuestToast(_frameDelta))
            .Add(FramePhase.Screen, () => MapHudTick(_frameDelta))
            .Add(FramePhase.Screen, UpdateInventoryTooltip)
            .Add(FramePhase.Screen, UpdateDeletePrompt)
            .Add(FramePhase.Screen, () => PickMarkerTick(_frameDelta))
            .Seal();
    }

    public override void _Process(double delta)
    {
        FrameClock.Pin(FrameClock.Live);
        if (!_worldReady) return;
        _frameDelta = delta;
        _frameNow = Now();
        _framePlan.Run();
    }

    private void CaptureFrameView()
    {
        _frameSelfPos = _self.Position;
        _frameCamera = _camera != null ? _camera.GlobalTransform : new Transform3D(Basis.Identity, _frameSelfPos);
    }

    private void SelfLocomotionTick()
    {
        if (_selfAnim == null || _selfDead) return;
        if (_frameNow < _selfActionUntil
            && _walkKeyHeld
            && !IsRootedByCast()
            && (_selfActionRank != ActionRankSkill || _movePressedEdge))
        {
            _selfActionUntil = 0;
            _selfClip = null;
        }
        if (_frameNow < _selfActionUntil) return;

        if (_selfActionUntil != 0) { _selfActionUntil = 0; _selfClip = null; }
        string locomotion = !_selfMoving
            ? _selfSitting ? "sit" : "idle"
            : _selfMovingBackward
                ? "walk_reverse"
                : _running ? "run" : "walk";
        if (_selfClip == locomotion) return;
        bool combatStance = locomotion == "idle" && SelfCombatStanceReady();
        var stanceGear = combatStance ? SelfGear() : null;
        PlayClipOn(
            _selfAnim,
            ref _selfClip,
            locomotion,
            combatStance ? StanceIdleClips(stanceGear) : null,
            combatStance ? StanceIdleSlot(stanceGear) : -1);
    }

    private void MapHudTick(double delta)
    {
        _mapHudAccum += delta;
        if (_mapHudAccum < MapHudInterval) return;
        _mapHudAccum = 0;
        UpdateMiniMap();
        UpdateFullMap();
    }

    private (float x, float z) WorldToKo(Vector3 world)
        => _grid != null ? _grid.WorldToKo(world) : Coord.ToKo(world.X, world.Z);

    private float? FxGroundHeight(float worldX, float worldZ)
    {
        if (_grid == null) return null;
        var (koX, koZ) = _grid.WorldToKo(new Vector3(worldX, 0f, worldZ));
        if (!_grid.SampleHeight(koX, koZ, out float gy)) return null;
        return GroundPos(koX, koZ, gy, 0f).Y;
    }
    public override void _ExitTree()
    {
        FrameClock.Release();
        HudLayout.EditMode = false;
        GameCursor.Disable();
        CrowdDispose();
        Net.I.EntitySpawnEvent -= OnSpawn;
        Net.I.EntityMoveEvent -= OnMove;
        Net.I.EntityRotateEvent -= OnRotate;
        Net.I.EntityOutEvent -= OnOut;
        Net.I.EntityHpEvent -= OnEntityHp;
        Net.I.EntityHpSyncEvent -= OnEntityHpSync;
        Net.I.AttackEvent -= OnAttack;
        Net.I.MagicEvent -= OnMagic;
        Net.I.BuffExpiredEvent -= OnBuffExpired;
        Net.I.DeadEvent -= OnDead;
        Net.I.SelfHpEvent -= OnSelfHp;
        Net.I.SelfMpEvent -= OnSelfMp;
        Net.I.RegeneEvent -= OnRegene;
        GetViewport().SizeChanged -= RefreshInventoryUI;
        Net.I.ItemMoveResultEvent -= OnItemMoveResult;
        Net.I.ItemRemoveResultEvent -= OnItemRemoveResult;
        Net.I.ItemStatsEvent -= OnItemStats;
        Net.I.InventorySlotEvent -= OnInventorySlotUpdate;
        Net.I.ItemGainedEvent -= OnItemGained;
        Net.I.InventoryGridRefreshEvent -= OnInventoryGridRefresh;
        Net.I.GoldChangeEvent -= OnInventoryGoldChange;
        Net.I.LookChangeEvent -= OnLookChange;
        TeardownFacets();
        Net.I.TimeEvent -= OnServerTime;
        Net.I.WarpEvent -= OnWarp;
        Net.I.SkillDataEvent -= OnSkillData;
        Config.GraphicsChanged -= OnGraphicsChanged;
        Config.EffectsChanged -= CullMapFx;
        KeyBinds.Changed -= BuildHotkeys;
    }
}
