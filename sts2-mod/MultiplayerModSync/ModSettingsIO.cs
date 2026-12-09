using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;

namespace MultiplayerModSync;

/// <summary>ゲームの MOD 設定（settings.save の mod_settings）の読み書き</summary>
public static class ModSettingsIO
{
    static ModSettings Settings => SaveManager.Instance?.SettingsSave?.ModSettings;

    public static IEnumerable<Mod> AllMods() =>
        (ModManager.Mods ?? new List<Mod>()).Where(m => m.manifest != null && m.state != ModLoadState.DisabledDuplicate);

    /// <summary>設定上で有効か（次回起動時に読み込まれるか）</summary>
    public static bool IsEnabled(Mod m) => Settings == null || !Settings.IsModDisabled(m);

    public static Mod Find(string id) => AllMods().FirstOrDefault(m => string.Equals(m.manifest.id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>mod を有効にするときに一緒に有効にする必要がある前提 MOD（再帰）</summary>
    public static List<Mod> Dependencies(Mod m)
    {
        var outList = new List<Mod>();
        void Walk(Mod x)
        {
            foreach (var d in x.manifest.dependencies ?? new List<ModDependency>())
            {
                var dm = Find(d?.id);
                if (dm != null && dm != m && !outList.Contains(dm)) { outList.Add(dm); Walk(dm); }
            }
        }
        Walk(m);
        return outList;
    }

    /// <summary>有効/無効を設定に書いて保存する。newWorkshop は購読したばかりでまだ読み込まれていない MOD の id</summary>
    public static void Save(Dictionary<Mod, bool> enabled, IEnumerable<string> newWorkshop)
    {
        var save = SaveManager.Instance.SettingsSave;
        save.ModSettings ??= new ModSettings();
        var list = save.ModSettings.ModList;
        foreach (var (mod, on) in enabled)
        {
            var e = list.FirstOrDefault(x => x.Id == mod.manifest.id && x.Source == mod.modSource);
            if (e == null) { e = new SettingsSaveMod(mod); list.Add(e); }
            e.IsEnabled = on;
        }
        foreach (var id in newWorkshop ?? Array.Empty<string>())
        {
            var e = list.FirstOrDefault(x => x.Id == id && x.Source == ModSource.SteamWorkshop);
            if (e == null) list.Add(new SettingsSaveMod { Id = id, Source = ModSource.SteamWorkshop, IsEnabled = true });
            else e.IsEnabled = true;
        }
        SaveManager.Instance.SaveSettings();
        ModEntry.Log($"saved mod settings ({enabled.Count(x => x.Value)} enabled)");
    }

    /// <summary>ゲームを再起動する（MOD の読み込みは起動時にしか変わらないため）</summary>
    public static void Restart()
    {
        ModEntry.Log("restarting game");
        OS.CreateProcess(OS.GetExecutablePath(), OS.GetCmdlineArgs());
        (Engine.GetMainLoop() as SceneTree)?.Quit();
    }
}
