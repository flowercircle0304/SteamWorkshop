using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Modding;

namespace MultiplayerModSync;

/// <summary>ホストで有効な MOD</summary>
public class HostMod
{
    public string Id;
    public string Version;
    public ulong WorkshopId;      // 0 = 不明（ホストにこの MOD が入っていないとき）
    public string Name;
    public bool AffectsGameplay = true;
}

/// <summary>ホストの MOD 構成。参加時のハンドシェイクと、ホストの Steam ロビー情報から作る</summary>
public class HostMods
{
    public List<HostMod> Mods = new();
    public string HostName;

    public HostMod Find(string id) => Mods.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>ゲームのハンドシェイクの "id-version" 形式から作る</summary>
    public static HostMods FromHandshake(List<string> gameplay, List<string> other)
    {
        var known = (ModManager.Mods ?? new List<Mod>()).Select(m => m.manifest?.id).Where(x => x != null).ToList();
        var h = new HostMods();
        foreach (var s in gameplay ?? new List<string>()) h.Mods.Add(Parse(s, known, true));
        foreach (var s in other ?? new List<string>()) h.Mods.Add(Parse(s, known, false));
        // ロビー情報（ホストもこの MOD を入れている場合）があれば、ワークショップ ID と名前を補う
        var lobby = LobbySync.LastHostMods;
        if (lobby != null)
        {
            h.HostName = lobby.HostName;
            foreach (var m in h.Mods)
            {
                var l = lobby.Find(m.Id);
                if (l != null) { m.WorkshopId = l.WorkshopId; m.Name = l.Name; }
            }
        }
        return h;
    }

    static HostMod Parse(string s, List<string> known, bool gameplay)
    {
        // "id-version"。id に "-" が入ることがあるので、このPCにある id と前方一致するものを優先する
        string id = known.Where(k => s.StartsWith(k + "-", StringComparison.OrdinalIgnoreCase)).OrderByDescending(k => k.Length).FirstOrDefault();
        string ver;
        if (id != null) ver = s.Substring(id.Length + 1);
        else
        {
            int i = s.LastIndexOf('-');
            id = i > 0 ? s.Substring(0, i) : s;
            ver = i > 0 ? s.Substring(i + 1) : "";
        }
        return new HostMod { Id = id, Version = ver, AffectsGameplay = gameplay };
    }

    // ---- Steam ロビー情報との変換: "id|version|workshopId|gameplay(1/0)|name" を改行区切り
    public string Serialize() => string.Join("\n", Mods.Select(m =>
        string.Join("|", Esc(m.Id), Esc(m.Version), m.WorkshopId, m.AffectsGameplay ? 1 : 0, Esc(m.Name))));

    public static HostMods Deserialize(string s)
    {
        var h = new HostMods();
        foreach (var line in (s ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = line.Split('|');
            if (p.Length < 4) continue;
            ulong.TryParse(p[2], out var ws);
            h.Mods.Add(new HostMod { Id = p[0], Version = p[1], WorkshopId = ws, AffectsGameplay = p[3] == "1", Name = p.Length > 4 ? p[4] : null });
        }
        return h;
    }

    static string Esc(string s) => (s ?? "").Replace("|", "/").Replace("\n", " ");

    /// <summary>このPCで有効になっている MOD（ホストとして公開する用）</summary>
    public static HostMods FromLocal()
    {
        var h = new HostMods();
        foreach (var m in ModManager.Mods ?? new List<Mod>())
        {
            if (m.manifest == null || m.state != ModLoadState.Loaded) continue;
            h.Mods.Add(new HostMod
            {
                Id = m.manifest.id, Version = m.manifest.version, Name = m.manifest.name,
                WorkshopId = m.workshopId ?? 0, AffectsGameplay = m.manifest.affectsGameplay,
            });
        }
        return h;
    }
}
