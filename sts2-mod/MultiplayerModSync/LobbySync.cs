using System;
using System.IO;
using Godot;
using Steamworks;

namespace MultiplayerModSync;

/// <summary>
/// Steam ロビーで MOD 構成を受け渡す。
/// ホスト: ロビーを作ったら、有効な MOD の一覧（ワークショップ ID 付き）をロビー情報に書く。
/// 参加者: ロビーに入ったら読み取っておく（参加を断られても、足りない MOD を購読できるように）。
/// </summary>
public static class LobbySync
{
    const string Key = "mms_mods";
    static Callback<LobbyEnter_t> _enter;
    public static HostMods LastHostMods;

    public static void Init()
    {
        try { _enter = Callback<LobbyEnter_t>.Create(OnLobbyEnter); }
        catch (Exception e) { ModEntry.Log("steam callback failed: " + e.Message); }
    }

    static void OnLobbyEnter(LobbyEnter_t ev)
    {
        try
        {
            var lobby = new CSteamID(ev.m_ulSteamIDLobby);
            var owner = SteamMatchmaking.GetLobbyOwner(lobby);
            if (owner == SteamUser.GetSteamID())
            {
                var data = HostMods.FromLocal().Serialize();
                SteamMatchmaking.SetLobbyData(lobby, Key, data);
                ModEntry.Log($"published {data.Split('\n').Length} mods to lobby");
                return;
            }
            var s = SteamMatchmaking.GetLobbyData(lobby, Key);
            LastHostMods = string.IsNullOrEmpty(s) ? null : HostMods.Deserialize(s);
            if (LastHostMods != null) LastHostMods.HostName = SteamFriends.GetFriendPersonaName(owner);
            LastLobby.Save(ev.m_ulSteamIDLobby, owner.m_SteamID);
            ModEntry.Log($"entered lobby of {owner.m_SteamID}; host mod info: {(LastHostMods == null ? "none" : LastHostMods.Mods.Count + " mods")}");
        }
        catch (Exception e) { ModEntry.Log("lobby enter failed: " + e.Message); }
    }
}

/// <summary>最後に入ろうとしたロビー（再起動後にもう一度参加するため）</summary>
public static class LastLobby
{
    static string FilePath => ProjectSettings.GlobalizePath("user://multiplayer_mod_sync_lobby.txt");

    public static void Save(ulong lobby, ulong owner)
    {
        try { File.WriteAllText(FilePath, $"{lobby}\n{owner}\n{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"); } catch { }
    }

    /// <summary>1 時間以内に入ろうとしたロビー</summary>
    public static (ulong lobby, ulong owner)? Load()
    {
        try
        {
            var p = File.ReadAllText(FilePath).Split('\n');
            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - long.Parse(p[2]) > 3600) return null;
            return (ulong.Parse(p[0]), ulong.Parse(p[1]));
        }
        catch { return null; }
    }

    public static void Clear() { try { File.Delete(FilePath); } catch { } }

    /// <summary>Steam 経由でロビーに参加する（ゲームの「フレンドに参加」と同じ流れになる）</summary>
    public static void Join((ulong lobby, ulong owner) l)
    {
        OS.ShellOpen($"steam://joinlobby/2868840/{l.lobby}/{l.owner}");
    }
}
