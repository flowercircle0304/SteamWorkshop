using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace MultiplayerModSync;

/// <summary>MOD の入口。ゲームが読み込み時に Init を呼ぶ</summary>
[ModInitializer(nameof(Init))]
public static class ModEntry
{
    public const string Id = "MultiplayerModSync";
    static bool _f7Down;

    public static void Init()
    {
        try
        {
            new Harmony(Id).PatchAll(typeof(ModEntry).Assembly);
            LobbySync.Init();
            // 自前の Node を作らずに、毎フレームの処理を SceneTree のシグナルで行う
            if (Engine.GetMainLoop() is SceneTree tree)
                tree.ProcessFrame += OnFrame;
            Log("loaded");
        }
        catch (Exception e) { Log("init failed: " + e); }
    }

    static ulong _startMs = Time.GetTicksMsec();
    static bool _offered;

    static void OnFrame()
    {
        // 再起動直後: ホストのロビーにもう一度参加するか聞く（タイトル画面が出るのを少し待つ）
        if (!_offered && Time.GetTicksMsec() - _startMs > 8000)
        {
            _offered = true;
            try { SyncPanel.OfferRejoinIfNeeded(); } catch (Exception e) { Log("rejoin offer failed: " + e.Message); }
        }
        // F7: いつでも MOD のオン/オフ画面を開く・閉じる
        bool down = Input.IsKeyPressed(Key.F7);
        if (down && !_f7Down) SyncPanel.Toggle(null);
        _f7Down = down;
    }

    public static void Log(string msg) => GD.Print($"[{Id}] {msg}");
}

/// <summary>参加に失敗したエラー画面が作られるとき、MOD 不一致ならホストに合わせる画面を出す</summary>
[HarmonyPatch(typeof(NErrorPopup), nameof(NErrorPopup.Create), new[] { typeof(NetErrorInfo) })]
static class ErrorPopupPatch
{
    static void Postfix(NetErrorInfo info)
    {
        try
        {
            if (info.GetReason() != NetError.ModMismatch) return;
            var extra = info.ConnectionExtraInfo;
            // 自分がホストのとき（参加者の MOD が違う）は、ホストの構成を変える必要はない
            if (extra == null || extra.localIsHost) return;
            var host = HostMods.FromHandshake(extra.remoteInfo.gameplayAffectingMods, extra.remoteInfo.otherMods);
            ModEntry.Log($"mod mismatch with host: {host.Mods.Count} gameplay mods");
            // エラー画面が出たあとに、その上に開く
            Callable.From(() => SyncPanel.Open(host)).CallDeferred();
        }
        catch (Exception e) { ModEntry.Log("popup patch failed: " + e); }
    }
}
