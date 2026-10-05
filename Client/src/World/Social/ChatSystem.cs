using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LibreKO.Domain;
using LibreKO.Network;

namespace LibreKO;

internal sealed class ChatSystem
{
    private readonly IWorldContext _ctx;

    private VBoxContainer _root = null!;
    private HBoxContainer _tabBar = null!;
    private PanelContainer _logPanel = null!;
    private Button? _peek;
    private RichTextLabel? _peekText;
    private bool _chatExpanded;

    private const float PeekWidth = 404f;
    private const float PeekHeight = 46f;
    private const float PeekPad = 12f;
    private const float PeekGlyphSize = 26f;
    private HudLogText _scroll = null!;
    private HBoxContainer _inputRow = null!;
    private LineEdit _input = null!;
    private Label _chanLabel = null!;
    private StyleBoxFlat _panelStyle = null!;
    private HudLayout _layout = null!;
    private bool _active;
    private const float RestAlpha = 0.50f;
    private const int NoticeTop = 60;
    private float _backgroundAlpha = RestAlpha;

    private CanvasLayer _noticeLayer = null!;
    private Label _noticeLabel = null!;
    private int _noticeToken;

    internal const byte WhisperChannel = ChatChannel.Whisper;
    private const byte ChatRoomChannel = ChatChannel.ChatRoom;
    private const byte ClanRecruitChannel = ChatChannel.ClanRecruit;
    private const byte CommanderChannel = ChatChannel.Commander;
    private const int ChatLayer = 66;
    private const int NoticeLayer = 69;

    private byte _sendChannel = ChatChannel.General;
    private string _whisperName = "";
    private string? _pendingWhisper;
    private const ulong FloodIntervalMs = 300;
    private ulong _lastSubmitMs;
    private string _pendingWhisperTo = "";
    private string _lastWhisperFrom = "";

    private static readonly HashSet<string> ReplyCommands = new(StringComparer.OrdinalIgnoreCase) { "r", "reply" };
    private static readonly HashSet<string> WhisperCommands = new(StringComparer.OrdinalIgnoreCase) { "w", "tell" };
    private static readonly HashSet<string> CommandsOpenToEveryone = new(StringComparer.OrdinalIgnoreCase) { "setlevel" };

    private readonly Dictionary<byte, Button> _channelButtons = new();
    private const int LogMax = 200;
    private readonly Queue<GameChatLine> _log = new();

    internal ChatSystem(IWorldContext ctx) => _ctx = ctx;

    internal Func<string, bool>? LocalCommand;

    internal bool IsActive => _active || PluginTyping;

    internal bool PluginTyping { get; set; }

    internal IReadOnlyList<string> History => _log.Select(line => line.BbCode).ToArray();

    internal IReadOnlyList<GameChatLine> Lines => _log.ToArray();

    internal byte Channel => _sendChannel;

    internal string WhisperTarget => _whisperName;

    internal Control Panel => _root;

    private static (string Tag, string Col) ChanStyle(byte type) => type switch
    {
        ChatChannel.General      => ("",          "e8e8e8"),
        ChatChannel.Whisper      => ("whisper",   "ff7ad9"),
        ChatChannel.Party        => ("party",     "5fd95f"),
        ChatChannel.Shout        => ("shout",     "ff9a3c"),
        ChatChannel.Clan         => ("clan",      "46d3c0"),
        ChatChannel.Public       => ("GM",        "ffe24a"),
        ChatChannel.WarSystem    => ("GM",        "ffe24a"),
        ChatChannel.GameMaster   => ("GM",        "ffe24a"),
        CommanderChannel         => ("commander", "c8e66b"),
        ChatChannel.Trade        => ("trade",     "d2b48c"),
        ChatChannel.Alliance     => ("alliance",  "6fb7ff"),
        ChatChannel.SeekingParty => ("zone",      "9aa0a6"),
        ChatChannel.ClanOfficer  => ("officer",   "b48cff"),
        _                        => ("",          "e8e8e8"),
    };

    private static string NationCol(int nation, bool isGm) =>
        isGm ? "ffd24a" : nation switch { Nations.Karus => "e06666", Nations.ElMorad => "6fa8ff", _ => "dddddd" };

    private static string ChanName(byte type) => type switch
    {
        ChatChannel.General => "General", ChatChannel.Whisper => "Whisper", ChatChannel.Party => "Party",
        ChatChannel.Shout => "Shout", ChatChannel.Clan => "Clan", CommanderChannel => "Commander",
        ChatChannel.Alliance => "Alliance", ChatChannel.ClanOfficer => "Officer", _ => "General",
    };

    internal void SendText(string text) => Submit(text);

    internal void Build()
    {
        var layer = new CanvasLayer { Layer = ChatLayer };
        _ctx.Root.AddChild(layer);
        if (PluginHost.Ui.HudHidden(LibreKO.Plugins.HudPart.Chat))
        {
            layer.Visible = false;
            if (PluginHost.Ui.HudReplacement(LibreKO.Plugins.HudPart.Chat) is { } build)
            {
                var pluginLayer = new CanvasLayer { Layer = 66 };
                _ctx.Root.AddChild(pluginLayer);
                pluginLayer.AddChild(build());
            }
        }

        _root = new VBoxContainer
        {
            Size = new Vector2(490, 238),
            CustomMinimumSize = new Vector2(330, 170),
        };
        _root.AddThemeConstantOverride("separation", 4);
        layer.AddChild(_root);

        var bar = new HBoxContainer();
        _tabBar = bar;
        bar.AddThemeConstantOverride("separation", 4);
        _root.AddChild(bar);
        foreach (var (label, type) in new (string, byte)[]
                 {
                     ("All", ChatChannel.General), ("Shout", ChatChannel.Shout), ("Party", ChatChannel.Party),
                     ("Clan", ChatChannel.Clan), ("Commander", CommanderChannel), ("Alliance", ChatChannel.Alliance),
                 })
        {
            byte t = type;
            var b = new Button
            {
                Text = label,
                FocusMode = Control.FocusModeEnum.None,
                ToggleMode = true,
            };
            b.AddThemeFontSizeOverride("font_size", 11);
            b.AddThemeColorOverride("font_color", new Color("#d4d5d7"));
            b.AddThemeColorOverride("font_hover_color", Colors.White);
            b.AddThemeColorOverride("font_pressed_color", new Color("#f0c879"));
            b.AddThemeStyleboxOverride("normal", ChannelButtonStyle(
                new Color(0.025f, 0.028f, 0.034f, 0.88f), new Color(0.34f, 0.37f, 0.41f, 0.65f)));
            b.AddThemeStyleboxOverride("hover", ChannelButtonStyle(
                new Color(0.055f, 0.060f, 0.070f, 0.94f), new Color(0.68f, 0.71f, 0.75f, 0.85f)));
            b.AddThemeStyleboxOverride("pressed", ChannelButtonStyle(
                new Color(0.095f, 0.082f, 0.050f, 0.98f), new Color("#c7984b")));
            b.Pressed += () => SetChannel(t);
            bar.AddChild(b);
            _channelButtons[t] = b;
        }
        RefreshChannelButtons();

        bar.AddChild(new Control
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var dim = new Button
        {
            Text = "◐",
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = "Background opacity",
        };
        dim.AddThemeFontSizeOverride("font_size", 11);
        dim.AddThemeColorOverride("font_color", new Color("#d4d5d7"));
        dim.AddThemeColorOverride("font_hover_color", Colors.White);
        dim.AddThemeStyleboxOverride("normal", ChannelButtonStyle(
            new Color(0.025f, 0.028f, 0.034f, 0.88f), new Color(0.34f, 0.37f, 0.41f, 0.65f)));
        dim.AddThemeStyleboxOverride("hover", ChannelButtonStyle(
            new Color(0.055f, 0.060f, 0.070f, 0.94f), new Color(0.68f, 0.71f, 0.75f, 0.85f)));
        dim.Pressed += () => _layout.CycleBackgroundOpacity();
        bar.AddChild(dim);

        var panel = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _logPanel = panel;
        _panelStyle = new StyleBoxFlat { BgColor = new Color(0, 0, 0, RestAlpha) };
        foreach (var s in new[] { "left", "right", "top", "bottom" }) _panelStyle.Set($"content_margin_{s}", 7f);
        _panelStyle.SetCornerRadiusAll(6);
        _panelStyle.SetBorderWidthAll(1);
        _panelStyle.BorderColor = new Color(UiTheme.Edge, 0.25f);
        panel.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(panel);

        _scroll = new HudLogText
        {
            LineCapacity = LogMax,
            ScrollbarOnLeft = true,
            BbcodeEnabled = true,
            ScrollActive = true,
            ScrollFollowing = true,
            FitContent = false,
            SelectionEnabled = true,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, 110),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _scroll.AddThemeFontSizeOverride("normal_font_size", 13);
        panel.AddChild(_scroll);

        _inputRow = new HBoxContainer();
        _inputRow.AddThemeConstantOverride("separation", 6);
        _root.AddChild(_inputRow);
        _inputRow.AddChild(new Control
        {
            CustomMinimumSize = new Vector2(18, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        _chanLabel = new Label { VerticalAlignment = VerticalAlignment.Center };
        _chanLabel.AddThemeFontSizeOverride("font_size", 13);
        _inputRow.AddChild(_chanLabel);
        _input = new LineEdit
        {
            MaxLength = 128,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            PlaceholderText = "Enter to chat — @name whisper · ! shout · # party · $ clan · % commander · & alliance · / command",
        };
        _input.TextSubmitted += Submit;
        _inputRow.AddChild(_input);
        SetInputRowActive(false);

        if (Platform.TouchUi) BuildChatPeek();
        AttachLayout(_root);

        Info("Welcome to LibreKO. Press Enter to chat.");

        BuildNoticeBanner();

        Net.I.ChatEvent += OnChat;
        Net.I.ChatTargetEvent += OnChatTarget;
        Net.I.NoticeEvent += OnNotice;
    }

    internal void DetachNetwork()
    {
        Net.I.ChatEvent -= OnChat;
        Net.I.ChatTargetEvent -= OnChatTarget;
        Net.I.NoticeEvent -= OnNotice;
    }

    internal void Dispose() => DetachNetwork();

    private static StyleBoxFlat ChannelButtonStyle(Color background, Color edge)
    {
        var style = new StyleBoxFlat { BgColor = background, BorderColor = edge };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        style.ContentMarginLeft = style.ContentMarginRight = 9;
        style.ContentMarginTop = style.ContentMarginBottom = 4;
        return style;
    }

    internal void AttachLayout(Control target, Func<Vector2>? floating = null, bool persist = true)
    {
        target.Modulate = Colors.White;
        _layout = HudLayout.Attach(
            target, persist ? "hud_chat" : "uilab_actual_chat", null, floating,
            resizable: !Platform.TouchUi,
            defaultSize: new Vector2(490, 238),
            minimumSize: Platform.TouchUi ? Vector2.Zero : new Vector2(330, 170),
            persist: persist,
            resizeCorner: HudLayout.Corner.TopRight,
            moveCorner: HudLayout.Corner.BottomLeft,
            moveGripAlwaysVisible: floating != null,
            resizeGripOffset: new Vector2(0, 23),
            backgroundOpacityChanged: alpha =>
            {
                _backgroundAlpha = alpha;
                _panelStyle.BgColor = new Color(0, 0, 0, alpha);
            },
            anchor: floating == null ? HudPlacement.ChatAnchor : null,
            anchorMargin: HudPlacement.ChatMargin);
    }

    private void BuildNoticeBanner()
    {
        _noticeLayer = new CanvasLayer { Layer = NoticeLayer, Visible = false };
        _ctx.Root.AddChild(_noticeLayer);

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0, AnchorBottom = 0,
            GrowHorizontal = Control.GrowDirection.Both,
            OffsetTop = NoticeTop,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        panel.AddThemeStyleboxOverride("panel", World.QuestToastStyle());
        _noticeLayer.AddChild(panel);
        NoticePanel = panel;

        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 6);
        panel.AddChild(rows);
        rows.AddChild(World.QuestToastRule());
        var m = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        UiTheme.Margins(m, 58, 3, 58, 3);
        rows.AddChild(m);
        _noticeLabel = UiTheme.Text("", 16, UiTheme.GoldBright, HorizontalAlignment.Center);
        _noticeLabel.AddThemeConstantOverride("font_embolden", 1);
        _noticeLabel.AddThemeConstantOverride("outline_size", 4);
        _noticeLabel.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
        m.AddChild(_noticeLabel);
        rows.AddChild(World.QuestToastRule());
    }

    internal Control NoticePanel { get; private set; } = null!;

    internal void ShowNoticePreview(string msg) => OnNotice(msg);

    private const byte ClanChannel = 6;

    private void ShowServerLine(ChatLine line)
    {
        var (tag, col) = ChanStyle(line.Type);
        Append(new GameChatLine(line.Type, "", line.Type == ClanChannel
            ? $"[color=#{col}][lb]{tag}[rb] {BbCode.Esc(line.Message)}[/color]"
            : $"[color=#{col}]{BbCode.Esc(line.Message)}[/color]"));
    }

    private void OnNotice(string msg)
    {
        Info(msg);
        _noticeLabel.Text = msg;
        _noticeLayer.Visible = true;
        int token = ++_noticeToken;
        double secs = Mathf.Clamp(3.5 + msg.Length * 0.04, 4.0, 12.0);
        var tree = _ctx.Root.GetTree();
        if (tree == null) return;
        tree.CreateTimer(secs).Timeout += () => {
            if (_noticeToken == token && _noticeLayer != null && GodotObject.IsInstanceValid(_noticeLayer))
                _noticeLayer.Visible = false;
        };
    }

    internal void Open()
    {
        if (PluginHost.Ui.HudHidden(HudPart.Chat))
        {
            PluginHost.Game.RaiseChatInputRequested();
            return;
        }
        _active = true;
        SetInputRowActive(true);
        _panelStyle.BgColor = new Color(0, 0, 0, _backgroundAlpha);
        UpdateChanIndicator();
        _input.Clear();
        _input.GrabFocus();
    }

    internal void Close()
    {
        _active = false;
        _input.ReleaseFocus();
        _input.Clear();
        SetInputRowActive(false);
        _panelStyle.BgColor = new Color(0, 0, 0, _backgroundAlpha);
    }

    private void SetInputRowActive(bool active)
    {
        _inputRow.Modulate = active ? Colors.White : new Color(1, 1, 1, 0);
        _inputRow.MouseFilter = active
            ? Control.MouseFilterEnum.Pass
            : Control.MouseFilterEnum.Ignore;
        _input.MouseFilter = active
            ? Control.MouseFilterEnum.Stop
            : Control.MouseFilterEnum.Ignore;
        _input.Editable = active;
        _input.FocusMode = active
            ? Control.FocusModeEnum.All
            : Control.FocusModeEnum.None;
    }

    internal void SetPreviewState(bool inputActive, byte channel)
    {
        _active = inputActive;
        SetChannel(channel);
        SetInputRowActive(inputActive);
        if (inputActive) UpdateChanIndicator();
    }

    internal void SetChannel(byte channel)
    {
        _sendChannel = channel;
        RefreshChannelButtons();
        if (_active) UpdateChanIndicator();
        PluginHost.Game.RaiseChatChannel();
    }

    internal bool Selectable(byte channel) => _channelButtons.ContainsKey(channel) || channel == WhisperChannel;

    private void RefreshChannelButtons()
    {
        foreach (var (channel, button) in _channelButtons)
            button.SetPressedNoSignal(channel == _sendChannel);
    }

    private void UpdateChanIndicator()
    {
        var (_, col) = ChanStyle(_sendChannel);
        string name = _sendChannel == WhisperChannel && _whisperName.Length > 0 ? $"To {_whisperName}" : ChanName(_sendChannel);
        _chanLabel.Text = $"[{name}]";
        _chanLabel.AddThemeColorOverride("font_color", new Color("#" + col));
    }

    private void Submit(string text)
    {
        text = text.TrimEnd();
        if (text.Length == 0) { Close(); return; }

        if (text[0] == '/' && LocalCommand?.Invoke(text.Substring(1).Trim()) == true) { Close(); return; }
        if (text[0] == '/' && RunSlashCommand(text.Substring(1).Trim())) { Close(); return; }

        ulong now = Time.GetTicksMsec();
        if (now - _lastSubmitMs < FloodIntervalMs)
        {
            Info("You are sending messages too quickly.");
            return;
        }
        _lastSubmitMs = now;

        var (chan, body, target) = Parse(text);

        if (target.Length > 0)
        {
            _pendingWhisper = body.Length > 0 ? body : null;
            _pendingWhisperTo = target;
            Net.I.SendChatTarget(target);
        }
        else if (chan == WhisperChannel)
        {
            if (_whisperName.Length == 0)
                Info("No whisper target. Use @name message to start a whisper.");
            else if (body.Length > 0)
            {
                Net.I.SendChat(body, WhisperChannel);
                AppendWhisperEcho(_whisperName, body);
            }
        }
        else if (body.Length > 0)
        {
            if (chan == CommanderChannel && Net.I.MyClan.Fame != ClanRanks.CommandCaptain)
                Info("Only war captains can use commander chat.");
            else if (chan == ChatRoomChannel)
                Net.I.SendChatRoomSay(body);
            else if (chan == ClanRecruitChannel)
                Info("Clan recruitment chat is not available yet.");
            else
                Net.I.SendChat(body, chan);
        }

        Close();
    }

    private bool RunSlashCommand(string command)
    {
        int sp = command.IndexOf(' ');
        string word = sp < 0 ? command : command[..sp];
        string args = sp < 0 ? "" : command[(sp + 1)..].Trim();

        if (ReplyCommands.Contains(word))
        {
            if (_lastWhisperFrom.Length == 0) Info("No one has whispered you yet.");
            else if (args.Length == 0) WhisperOpened?.Invoke(_lastWhisperFrom);
            else SendWhisper(_lastWhisperFrom, args);
            return true;
        }

        if (WhisperCommands.Contains(word))
        {
            int gap = args.IndexOf(' ');
            string name = gap < 0 ? args : args[..gap];
            string message = gap < 0 ? "" : args[(gap + 1)..].Trim();
            if (name.Length == 0) Info($"Usage: /{word} <name> <message>");
            else if (message.Length == 0) WhisperOpened?.Invoke(name);
            else SendWhisper(name, message);
            return true;
        }

        if (Net.I.IsGm || CommandsOpenToEveryone.Contains(word)) return false;
        Info($"Unknown command: /{word}");
        return true;
    }

    internal Action<string, string>? WhisperEcho;
    internal Action<string, string>? WhisperNotice;
    internal Action<string>? WhisperOpened;

    internal void SendWhisper(string target, string message)
    {
        if (target.Length == 0 || message.Length == 0) return;
        _pendingWhisper = message;
        _pendingWhisperTo = target;
        Net.I.SendChatTarget(target);
    }

    private (byte chan, string body, string target) Parse(string text)
    {
        char c = text[0];
        string rest = text.Substring(1).TrimStart();
        switch (c)
        {
            case '@':
            {
                int sp = rest.IndexOf(' ');
                string name = sp < 0 ? rest : rest.Substring(0, sp);
                string msg = sp < 0 ? "" : rest.Substring(sp + 1);
                return (WhisperChannel, msg, name);
            }
            case '!': return (ChatChannel.Shout, rest, "");
            case '#': return (ChatChannel.Party, rest, "");
            case '$': return (ChatChannel.Clan, rest, "");
            case '%': return (CommanderChannel, rest, "");
            case '&': return (ChatChannel.Alliance, rest, "");
            case '~': return (ChatChannel.ClanOfficer, rest, "");
            case '|': return (ChatChannel.ClanRecruit, rest, "");
            case '\\': return (ChatChannel.ChatRoom, rest, "");
            case '/': return (ChatChannel.General, "+" + text.Substring(1), "");
            case '+': return (ChatChannel.General, text, "");
            default:  return (_sendChannel, text, "");
        }
    }

    private void OnChat(ChatLine line)
    {
        if (line.Type == WhisperChannel)
        {
            if (line.Name.Length > 0 && !string.Equals(line.Name, Net.I.LastEnter.Name, StringComparison.OrdinalIgnoreCase))
            {
                _lastWhisperFrom = line.Name;
                Record(new GameChatLine(WhisperChannel, line.Name, WhisperBbCode($"{BbCode.Esc(line.Name)} » {BbCode.Esc(line.Message)}")));
            }
            return;
        }

        if (line.CharId < 0 && line.Name.Length == 0)
        {
            ShowServerLine(line);
            return;
        }

        string text = Understandable(line) ? line.Message : Garble(line.Message);

        var (tag, col) = ChanStyle(line.Type);
        string nameCol = NationCol(line.Nation, line.IsGm);
        var b = new System.Text.StringBuilder();
        if (tag.Length > 0) b.Append($"[color=#{col}][lb]{tag}[rb] [/color]");
        b.Append($"[color=#{nameCol}]{BbCode.Esc(line.Name)}[/color]");
        b.Append(line.Type == WhisperChannel ? "[color=#ff7ad9] » [/color]" : ": ");
        b.Append($"[color=#{col}]{BbCode.Esc(text)}[/color]");
        Append(new GameChatLine(line.Type, line.Name, b.ToString()));

        ShowBubble(line.CharId, line.Type, text);
    }

    private static bool Understandable(ChatLine line)
        => line.IsGm
        || line.Nation == 0
        || line.Nation == Net.I.Nation
        || Net.I.CurrentZoneAbility.CanTalk
        || line.Type is not (ChatChannel.General or ChatChannel.Shout or ChatChannel.Trade);

    private static string Garble(string message)
    {
        var scrambled = new char[message.Length];
        for (int i = 0; i < scrambled.Length; i++)
            scrambled[i] = (char)(GD.Randi() % GarbleSpan + GarbleFirst);
        return new string(scrambled);
    }

    private const uint GarbleSpan = 10;
    private const char GarbleFirst = '!';
    private const double BubbleDur = 6.0;
    private const double BubbleFade = 1.2;
    private const float BubbleHeadY = 2.35f;
    private const float BubbleWrap = 360f;
    private const float BubblePad = 0.09f;
    private const float BubbleFrame = 0.035f;
    private const float BubbleBorderAlpha = 0.92f;
    private const int BubbleBorderPriority = 10;
    private const int BubbleBackPriority = 11;
    private const int BubbleTextPriority = 12;
    private const int BubbleFontSize = 48;
    private const int BubbleOutlineSize = 10;
    private const float BubblePixelSize = 0.005f;
    private const int BubbleTextureSize = 96;
    private const float BubbleCornerRadius = 18f;
    private static readonly Color BubbleBack = new(0.05f, 0.05f, 0.07f, 0.62f);
    private static readonly Color BubbleOutline = new(0, 0, 0, 0.95f);

    private sealed class Bubble
    {
        public Node3D Holder = null!;
        public Node3D Host = null!;
        public Label3D Label = null!;
        public MeshInstance3D Border = null!;
        public MeshInstance3D Back = null!;
        public double Start;
        public bool Exempt;
        public bool Sized;
        public float Alpha = 1f;
    }

    private readonly Dictionary<int, Bubble> _bubbles = new();
    private readonly Stack<Bubble> _bubblePool = new();
    private readonly Dictionary<Color, StandardMaterial3D> _bubbleBorderMats = new();
    private StandardMaterial3D? _bubbleBackMat;
    private readonly Dictionary<byte, Color> _chanColors = new();
    private static QuadMesh? _bubbleQuad;

    private readonly List<int> _expiredBubbles = new();

    private void ShowBubble(int charId, byte type, string message)
    {
        Node3D? host = _ctx.BodyOf(charId);
        if (host == null || message.Length == 0) return;

        var self = _ctx.BodyOf(_ctx.SelfCharId);
        bool exempt = BubbleBudget.Exempt(charId == _ctx.SelfCharId, type);
        _bubbles.TryGetValue(charId, out var old);
        int farthestId = FarthestBubble(self, charId, out float farthest);
        int active = old == null ? _bubbles.Count : _bubbles.Count - 1;
        switch (BubbleBudget.Judge(DistanceSquared(self, host), exempt, active, farthest))
        {
            case BubbleVerdict.Reject:
                return;
            case BubbleVerdict.ReplaceFarthest:
                RecycleBubble(_bubbles[farthestId]);
                _bubbles.Remove(farthestId);
                break;
        }
        if (old != null)
        {
            RecycleBubble(old);
            _bubbles.Remove(charId);
        }

        var bubble = TakeBubble();
        bubble.Host = host;
        bubble.Exempt = exempt;
        var col = ChanColor(type);
        bubble.Label.Text = message;
        bubble.Label.Modulate = col;
        bubble.Border.MaterialOverride = BubbleBorderMat(col);
        bubble.Border.Visible = false;
        bubble.Back.Visible = false;
        bubble.Start = _ctx.Now;
        bubble.Sized = false;
        SetBubbleAlpha(bubble, 1f);
        host.AddChild(bubble.Holder);
        _bubbles[charId] = bubble;
    }

    private int FarthestBubble(Node3D? self, int speaker, out float distanceSquared)
    {
        int id = -1;
        distanceSquared = 0f;
        foreach (var (charId, bubble) in _bubbles)
        {
            if (charId == speaker || !GodotObject.IsInstanceValid(bubble.Host)) continue;
            float rank = BubbleBudget.Rank(bubble.Exempt, DistanceSquared(self, bubble.Host));
            if (rank < distanceSquared) continue;
            distanceSquared = rank;
            id = charId;
        }
        return id;
    }

    private static float DistanceSquared(Node3D? self, Node3D host) =>
        self == null || self == host ? 0f : self.GlobalPosition.DistanceSquaredTo(host.GlobalPosition);

    private Color ChanColor(byte type)
    {
        if (!_chanColors.TryGetValue(type, out var color))
            _chanColors[type] = color = new Color("#" + ChanStyle(type).Col);
        return color;
    }

    private Bubble TakeBubble()
    {
        while (_bubblePool.TryPop(out var pooled))
            if (GodotObject.IsInstanceValid(pooled.Holder)) return pooled;

        var holder = new Node3D { Position = new Vector3(0, BubbleHeadY, 0) };
        var label = new Label3D
        {
            Width = BubbleWrap,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = BubbleFontSize,
            OutlineSize = BubbleOutlineSize,
            PixelSize = BubblePixelSize,
            OutlineModulate = BubbleOutline,
            RenderPriority = BubbleTextPriority,
        };
        var quad = _bubbleQuad ??= new QuadMesh();
        var bubble = new Bubble
        {
            Holder = holder,
            Label = label,
            Border = new MeshInstance3D { Mesh = quad },
            Back = new MeshInstance3D
            {
                Mesh = quad,
                MaterialOverride = _bubbleBackMat ??= BubbleMat(BubbleBack, BubbleBackPriority),
            },
        };
        holder.AddChild(label);
        holder.AddChild(bubble.Border);
        holder.AddChild(bubble.Back);
        return bubble;
    }

    private void RecycleBubble(Bubble b)
    {
        if (!GodotObject.IsInstanceValid(b.Holder)) return;
        b.Holder.GetParent()?.RemoveChild(b.Holder);
        _bubblePool.Push(b);
    }

    private StandardMaterial3D BubbleBorderMat(Color col)
    {
        if (!_bubbleBorderMats.TryGetValue(col, out var mat))
            _bubbleBorderMats[col] = mat = BubbleMat(new Color(col, BubbleBorderAlpha), BubbleBorderPriority);
        return mat;
    }

    internal void TickBubbles(double now)
    {
        if (_bubbles.Count == 0) return;
        var done = _expiredBubbles;
        done.Clear();
        foreach (var (id, b) in _bubbles)
        {
            if (!GodotObject.IsInstanceValid(b.Holder)) { done.Add(id); continue; }

            double t = now - b.Start;
            if (t >= BubbleDur) { RecycleBubble(b); done.Add(id); continue; }

            if (!b.Sized) SizeBubble(b);

            float a = t > BubbleDur - BubbleFade
                ? Mathf.Clamp((float)((BubbleDur - t) / BubbleFade), 0f, 1f) : 1f;
            if (a != b.Alpha) SetBubbleAlpha(b, a);
        }
        foreach (var id in done) _bubbles.Remove(id);
    }

    private static void SetBubbleAlpha(Bubble b, float alpha)
    {
        b.Alpha = alpha;
        float transparency = 1f - alpha;
        b.Label.Transparency = transparency;
        b.Border.Transparency = transparency;
        b.Back.Transparency = transparency;
    }

    private static void SizeBubble(Bubble b)
    {
        var aabb = b.Label.GetAabb();
        if (aabb.Size.X <= 0f || aabb.Size.Y <= 0f) return;

        var center = new Vector3(aabb.Position.X + aabb.Size.X / 2f, aabb.Position.Y + aabb.Size.Y / 2f, 0f);
        float frame = (BubblePad + BubbleFrame) * 2f;
        b.Border.Position = center;
        b.Border.Scale = new Vector3(aabb.Size.X + frame, aabb.Size.Y + frame, 1f);
        b.Back.Position = center;
        b.Back.Scale = new Vector3(aabb.Size.X + BubblePad * 2f, aabb.Size.Y + BubblePad * 2f, 1f);
        b.Border.Visible = true;
        b.Back.Visible = true;
        b.Sized = true;
    }

    private static StandardMaterial3D BubbleMat(Color c, int renderPriority) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = c,
        AlbedoTexture = BubbleTexture(),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
        BillboardKeepScale = true,
        NoDepthTest = true,
        RenderPriority = renderPriority,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
    };

    private static ImageTexture? _bubbleTex;
    private static ImageTexture BubbleTexture()
    {
        if (_bubbleTex != null) return _bubbleTex;
        const int s = BubbleTextureSize;
        const float r = BubbleCornerRadius;
        var img = Image.CreateEmpty(s, s, false, Image.Format.Rgba8);
        float h = s * 0.5f;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x + 0.5f - h) - (h - r), 0f);
                float dy = Mathf.Max(Mathf.Abs(y + 0.5f - h) - (h - r), 0f);
                float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                float a = Mathf.Clamp(0.5f - dist, 0f, 1f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        _bubbleTex = ImageTexture.CreateFromImage(img);
        return _bubbleTex;
    }

    private void OnChatTarget(int result, string name)
    {
        switch (result)
        {
            case Net.ChatTargetConnected:
                _whisperName = name;
                PluginHost.Game.RaiseChatChannel();
                if (_pendingWhisper is { } msg)
                {
                    Net.I.SendChat(msg, WhisperChannel);
                    AppendWhisperEcho(name, msg);
                    _pendingWhisper = null;
                }
                WhisperOpened?.Invoke(name);
                break;
            case Net.ChatTargetNotFound:
                WhisperNotice?.Invoke(_pendingWhisperTo, "Player not found.");
                _pendingWhisper = null;
                break;
            case Net.ChatTargetBlocked:
                WhisperNotice?.Invoke(_pendingWhisperTo, "That player is blocking whispers.");
                _pendingWhisper = null;
                break;
            case Net.ChatTargetCrossNation:
                WhisperNotice?.Invoke(_pendingWhisperTo, "You cannot whisper between nations in this zone.");
                _pendingWhisper = null;
                break;
            case Net.ChatTargetSenderBlocked:
                WhisperNotice?.Invoke(_pendingWhisperTo, "You have blocked whispers.");
                _pendingWhisper = null;
                break;
        }
    }

    private void AppendWhisperEcho(string name, string msg)
    {
        Record(new GameChatLine(WhisperChannel, Net.I.LastEnter.Name ?? "", WhisperBbCode($"» {BbCode.Esc(name)}: {BbCode.Esc(msg)}")));
        WhisperEcho?.Invoke(name, msg);
    }

    private static string WhisperBbCode(string escaped) => $"[color=#{ChanStyle(WhisperChannel).Col}]{escaped}[/color]";

    private void BuildChatPeek()
    {
        _peek = new Button
        {
            Name = "chat_peek",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(PeekWidth, PeekHeight),
        };
        var skin = new StyleBoxFlat
        {
            BgColor = new Color(0.015f, 0.018f, 0.024f, 0.30f),
            BorderColor = new Color(UiTheme.Edge, 0.18f),
        };
        skin.SetCornerRadiusAll(8);
        skin.SetBorderWidthAll(1);
        foreach (string state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            _peek.AddThemeStyleboxOverride(state, skin);

        var bubble = new ChatBubbleGlyph
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(PeekPad, (PeekHeight - PeekGlyphSize) * 0.5f),
            Size = Vector2.One * PeekGlyphSize,
        };
        _peek.AddChild(bubble);

        var centre = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        centre.OffsetLeft = PeekPad * 2f + PeekGlyphSize;
        centre.OffsetRight = -PeekPad;
        _peek.AddChild(centre);

        _peekText = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollActive = false,
            FitContent = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.Off,
            CustomMinimumSize = new Vector2(PeekWidth - PeekPad * 3f - PeekGlyphSize, 0f),
        };
        _peekText.AddThemeFontSizeOverride("normal_font_size", 15);
        centre.AddChild(_peekText);

        _peek.Pressed += () => SetChatExpanded(!_chatExpanded);
        _root.AddChild(_peek);
        _root.MoveChild(_peek, 0);
        SetChatExpanded(false);
    }

    private void SetChatExpanded(bool expanded)
    {
        _chatExpanded = expanded;
        if (_peek == null) return;
        _tabBar.Visible = expanded;
        _logPanel.Visible = expanded;
        _peek.Visible = !expanded;
    }

    private void UpdateChatPeek(string bbcode)
    {
        if (_peekText == null) return;
        _peekText.Text = bbcode;
    }

    internal void Info(string msg) => Append($"[color=#ffe24a]{BbCode.Esc(msg)}[/color]");

    internal void Append(string bbcode) => Append(new GameChatLine(GameChatLine.SystemChannel, "", bbcode));

    private void Append(GameChatLine line)
    {
        Record(line);
        UpdateChatPeek(line.BbCode);
        _scroll.AddLine(line.BbCode);
    }

    private void Record(GameChatLine line)
    {
        _log.Enqueue(line);
        if (_log.Count > LogMax) _log.Dequeue();
        PluginHost.Game.RaiseChatLine(line);
    }
}
