using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Modding;
using Steamworks;

namespace MultiplayerModSync;

/// <summary>
/// MOD のオン/オフ画面。
/// ホストの構成が分かっているとき（参加を MOD 不一致で断られたとき）は、ホストに合わせた状態を最初から選んでおく。
/// </summary>
public static class SyncPanel
{
    static CanvasLayer _layer;
    static HostMods _host;
    static readonly Dictionary<Mod, CheckBox> _boxes = new();
    static readonly HashSet<string> _subscribed = new(StringComparer.OrdinalIgnoreCase);
    static Label _summary;
    static bool _updating;

    static readonly Color Ok = new(0.55f, 0.85f, 0.55f), Warn = new(1f, 0.78f, 0.35f), Bad = new(1f, 0.55f, 0.5f), Dim = new(0.7f, 0.7f, 0.75f);

    public static bool IsOpen => _layer != null && GodotObject.IsInstanceValid(_layer);

    public static void Toggle(HostMods host)
    {
        if (IsOpen) Close(); else Open(host ?? LastHost());
    }

    /// <summary>直前に断られたホストの構成（あれば）</summary>
    static HostMods _lastHost;
    static HostMods LastHost() => _lastHost;

    public static void Open(HostMods host)
    {
        try
        {
            Close();
            _host = host;
            if (host != null) _lastHost = host;
            Build();
        }
        catch (Exception e) { ModEntry.Log("panel open failed: " + e); }
    }

    public static void Close()
    {
        if (IsOpen) _layer.QueueFree();
        _layer = null;
        _boxes.Clear();
    }

    // ---------------------------------------------------------------- 画面
    static void Build()
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        _layer = new CanvasLayer { Layer = 120 };
        tree.Root.AddChild(_layer);

        var root = new ColorRect { Color = new Color(0, 0, 0, 0.65f), MouseFilter = Control.MouseFilterEnum.Stop };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.Theme = MakeTheme();
        _layer.AddChild(root);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(980, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.1f, 0.13f, 0.98f), BorderColor = new Color(0.35f, 0.4f, 0.5f),
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
            ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = 18, ContentMarginBottom = 18,
        });
        center.AddChild(panel);

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 10);
        panel.AddChild(v);

        v.AddChild(Text(_host != null ? "ホストと MOD を合わせる" : "MOD のオン / オフ", 30, Colors.White));
        v.AddChild(Text(_host != null
            ? $"{(_host.HostName != null ? $"ホスト（{_host.HostName}）" : "ホスト")}とゲームプレイに影響する MOD が違うため、参加できませんでした。\n下の内容はホストに合わせて選んであります。「保存して再起動」を押すと、再起動後にもう一度参加できます。"
            : "チェックを切り替えて「保存して再起動」を押すと反映されます（MOD の読み込みはゲームの起動時にしか変わりません）。F7 で閉じます。",
            17, Dim, wrap: true));

        var rejoin = LastLobby.Load();
        if (_host == null && rejoin != null && File.Exists(RejoinFlag))
        {
            var row = new HBoxContainer();
            row.AddChild(Text("前回参加しようとしたロビーがあります。", 18, Warn));
            row.AddChild(Btn("ロビーに参加する", () => { File.Delete(RejoinFlag); Close(); LastLobby.Join(rejoin.Value); }));
            row.AddChild(Btn("参加しない", () => { File.Delete(RejoinFlag); LastLobby.Clear(); Open(null); }));
            v.AddChild(row);
        }

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 460), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        v.AddChild(scroll);
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(list);
        FillList(list);

        _summary = Text("", 17, Warn, wrap: true);
        v.AddChild(_summary);

        var btns = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        btns.AddThemeConstantOverride("separation", 10);
        if (_host != null) btns.AddChild(Btn("ホストに合わせる", () => { PresetToHost(); UpdateSummary(); }));
        btns.AddChild(Btn("すべて有効", () => SetAll(true)));
        btns.AddChild(Btn("すべて無効", () => SetAll(false)));
        btns.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        btns.AddChild(Btn("保存のみ", () => Apply(false)));
        btns.AddChild(Btn("保存して再起動", () => Apply(true), primary: true));
        btns.AddChild(Btn("閉じる", Close));
        v.AddChild(btns);

        if (_host != null) PresetToHost();
        UpdateSummary();
    }

    static void FillList(VBoxContainer list)
    {
        _boxes.Clear();
        var mods = ModSettingsIO.AllMods().ToList();

        // ホストにあってこの PC に無い MOD
        if (_host != null)
        {
            var missing = _host.Mods.Where(h => h.AffectsGameplay && ModSettingsIO.Find(h.Id) == null).ToList();
            if (missing.Count > 0)
            {
                list.AddChild(Text($"このPCに無い MOD（{missing.Count}）", 20, Bad));
                foreach (var h in missing) list.AddChild(MissingRow(h));
                list.AddChild(new HSeparator());
            }
        }

        // ゲームプレイに影響する MOD → 影響しない MOD の順。ホストと違うものを先に
        int Rank(Mod m) => (m.manifest.affectsGameplay ? 0 : 2) + (Diff(m) != null ? 0 : 1);
        bool? lastGameplay = null;
        foreach (var m in mods.OrderBy(Rank).ThenBy(m => m.manifest.name ?? m.manifest.id))
        {
            if (lastGameplay != m.manifest.affectsGameplay)
            {
                lastGameplay = m.manifest.affectsGameplay;
                list.AddChild(Text(m.manifest.affectsGameplay
                    ? "ゲームプレイに影響する MOD（マルチプレイでは全員そろえる必要があります）"
                    : "ゲームプレイに影響しない MOD（人によって違っていても参加できます）", 18, Dim));
            }
            list.AddChild(ModRow(m));
        }
    }

    static Control ModRow(Mod m)
    {
        var row = new HBoxContainer();
        var box = new CheckBox
        {
            Text = $"{m.manifest.name ?? m.manifest.id}  {m.manifest.version}",
            ButtonPressed = ModSettingsIO.IsEnabled(m),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = $"{m.manifest.id}\n{m.manifest.description}",
        };
        _boxes[m] = box;
        box.Toggled += on =>
        {
            if (_updating) return;
            _updating = true;
            if (on) foreach (var d in ModSettingsIO.Dependencies(m)) if (_boxes.TryGetValue(d, out var db)) db.ButtonPressed = true;  // 前提 MOD も有効に
            _updating = false;
            UpdateSummary();
        };
        row.AddChild(box);

        var note = Diff(m);
        if (note != null) row.AddChild(Text(note.Value.text, 16, note.Value.color));
        if (m.state == ModLoadState.Failed) row.AddChild(Text("読み込みエラー", 16, Bad));

        var h = _host?.Find(m.manifest.id);
        if (h != null && !SameVersion(h.Version, m.manifest.version) && m.workshopId is ulong ws)
            row.AddChild(Btn("更新", () => { SteamUGC.DownloadItem(new PublishedFileId_t(ws), true); Toast("Steam で更新をダウンロードしています。終わったら再起動してください"); }));
        return row;
    }

    /// <summary>ホストとの違いの説明</summary>
    static (string text, Color color)? Diff(Mod m)
    {
        if (_host == null) return null;
        var h = _host.Find(m.manifest.id);
        if (m.manifest.affectsGameplay)
        {
            if (h == null) return ModSettingsIO.IsEnabled(m) ? ("ホストに無い → 無効にする", Warn) : null;
            if (!SameVersion(h.Version, m.manifest.version)) return ($"バージョン違い（ホスト {h.Version}）", Bad);
            if (!ModSettingsIO.IsEnabled(m)) return ("ホストにある → 有効にする", Warn);
            return ("ホストと同じ", Ok);
        }
        return h != null && !ModSettingsIO.IsEnabled(m) ? ("ホストは有効", Dim) : null;
    }

    static bool SameVersion(string a, string b) => string.Equals((a ?? "").TrimStart('v', 'V'), (b ?? "").TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase);

    static Control MissingRow(HostMod h)
    {
        var row = new HBoxContainer();
        row.AddChild(Text($"  {h.Name ?? h.Id}  {h.Version}", 18, Colors.White, expand: true));
        if (h.WorkshopId != 0)
        {
            Button b = null;
            b = Btn(_subscribed.Contains(h.Id) ? "購読済み" : "購読する", () =>
            {
                SteamUGC.SubscribeItem(new PublishedFileId_t(h.WorkshopId));
                _subscribed.Add(h.Id);
                b.Text = "購読済み"; b.Disabled = true;
                UpdateSummary();
            });
            b.Disabled = _subscribed.Contains(h.Id);
            row.AddChild(b);
            row.AddChild(Btn("ページ", () => SteamFriends.ActivateGameOverlayToWebPage($"https://steamcommunity.com/sharedfiles/filedetails/?id={h.WorkshopId}")));
        }
        else
        {
            row.AddChild(Text("ワークショップ ID 不明", 15, Dim));
            row.AddChild(Btn("ワークショップで探す", () => SteamFriends.ActivateGameOverlayToWebPage(
                $"https://steamcommunity.com/workshop/browse/?appid=2868840&searchtext={Uri.EscapeDataString(h.Name ?? h.Id)}")));
        }
        return row;
    }

    static void PresetToHost()
    {
        if (_host == null) return;
        _updating = true;
        foreach (var (m, box) in _boxes)
        {
            var h = _host.Find(m.manifest.id);
            if (m.manifest.affectsGameplay) box.ButtonPressed = h != null;
            else if (h != null) box.ButtonPressed = true;  // ホストで有効な前提 MOD など
        }
        // 有効にした MOD の前提 MOD
        foreach (var (m, box) in _boxes.ToList())
            if (box.ButtonPressed) foreach (var d in ModSettingsIO.Dependencies(m)) if (_boxes.TryGetValue(d, out var db)) db.ButtonPressed = true;
        _updating = false;
    }

    static void SetAll(bool on)
    {
        _updating = true;
        foreach (var b in _boxes.Values) b.ButtonPressed = on;
        _updating = false;
        UpdateSummary();
    }

    static void UpdateSummary()
    {
        if (_summary == null) return;
        int changed = _boxes.Count(x => x.Value.ButtonPressed != ModSettingsIO.IsEnabled(x.Key));
        var parts = new List<string> { changed > 0 ? $"変更 {changed} 件（再起動すると反映されます）" : "変更はありません" };
        if (_host != null)
        {
            var missing = _host.Mods.Where(h => h.AffectsGameplay && ModSettingsIO.Find(h.Id) == null).ToList();
            int notSub = missing.Count(h => !_subscribed.Contains(h.Id));
            if (_subscribed.Count > 0) parts.Add($"購読した {_subscribed.Count} 件は、Steam のダウンロードが終わってから再起動してください");
            if (notSub > 0) parts.Add($"足りない MOD が {notSub} 件あります");
            var verDiff = _boxes.Keys.Count(m => m.manifest.affectsGameplay && _host.Find(m.manifest.id) is HostMod h && !SameVersion(h.Version, m.manifest.version));
            if (verDiff > 0) parts.Add($"バージョン違いが {verDiff} 件あります（Steam で更新してください）");
        }
        _summary.Text = string.Join("\n", parts);
    }

    static string RejoinFlag => ProjectSettings.GlobalizePath("user://multiplayer_mod_sync_rejoin");

    static void Apply(bool restart)
    {
        try
        {
            ModSettingsIO.Save(_boxes.ToDictionary(x => x.Key, x => x.Value.ButtonPressed), _subscribed);
            if (restart)
            {
                if (_host != null && LastLobby.Load() != null) File.WriteAllText(RejoinFlag, "1");
                ModSettingsIO.Restart();
            }
            else { Toast("保存しました。次にゲームを起動したときに反映されます"); Close(); }
        }
        catch (Exception e) { ModEntry.Log("apply failed: " + e); Toast("保存できませんでした: " + e.Message); }
    }

    /// <summary>起動後: 再起動前にホストに合わせていたら、ロビーへの再参加を案内する</summary>
    public static void OfferRejoinIfNeeded()
    {
        if (File.Exists(RejoinFlag) && LastLobby.Load() != null && !IsOpen) Open(null);
    }

    // ---------------------------------------------------------------- 部品
    static Theme MakeTheme()
    {
        // ゲームのフォントに日本語が無い場合に備えて、Windows の日本語フォントを使う
        var font = new SystemFont { FontNames = new[] { "Yu Gothic UI", "Meiryo UI", "Meiryo", "MS UI Gothic", "Noto Sans CJK JP", "Noto Sans JP" } };
        return new Theme { DefaultFont = font, DefaultFontSize = 19 };
    }

    static Label Text(string s, int size, Color color, bool wrap = false, bool expand = false)
    {
        var l = new Label { Text = s, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        if (expand) l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (wrap) l.CustomMinimumSize = new Vector2(900, 0);
        return l;
    }

    static Button Btn(string s, Action onPress, bool primary = false)
    {
        var b = new Button { Text = s, CustomMinimumSize = new Vector2(0, 40) };
        if (primary)
        {
            b.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.2f, 0.45f, 0.8f), CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, ContentMarginLeft = 14, ContentMarginRight = 14 });
            b.AddThemeStyleboxOverride("hover", new StyleBoxFlat { BgColor = new Color(0.27f, 0.53f, 0.9f), CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, ContentMarginLeft = 14, ContentMarginRight = 14 });
        }
        b.Pressed += () => { try { onPress(); } catch (Exception e) { ModEntry.Log("button failed: " + e); } };
        return b;
    }

    static void Toast(string s)
    {
        if (_summary != null && GodotObject.IsInstanceValid(_summary)) _summary.Text = s;
        ModEntry.Log(s);
    }
}
