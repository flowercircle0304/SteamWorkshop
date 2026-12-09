# Multiplayer Mod Sync（Slay the Spire 2 用 MOD）

マルチプレイで「MOD が一致しないため参加できません」と出たときに、ホストの MOD 構成に合わせてオン/オフし、ゲームを再起動して参加し直すための MOD です。

## できること

- **ホストに合わせる**: 参加を MOD 不一致で断られると、エラーの上に専用の画面が開きます。
  - ホストにある MOD は有効、ホストに無い「ゲームプレイに影響する MOD」は無効に、最初から選んであります。
  - 有効にする MOD の前提 MOD（BaseLib など）も自動で有効にします。
  - バージョンが違う MOD は「更新」ボタンで Steam から最新版を取り直せます。
  - このPCに無い MOD は、ホストもこの MOD を入れていれば「購読する」ボタンで購読できます（入れていなければ「ワークショップで探す」）。
- **保存して再起動**: 設定を保存してゲームを再起動します。起動後に「ロビーに参加する」を押すと、さっきのホストのロビーにもう一度参加します。
- **F7**: いつでも MOD のオン/オフ画面を開けます（ゲーム標準の MOD 画面と同じ設定を変更します）。

MOD の読み込みはゲームの起動時にしか変わらないため、切り替えには再起動が必要です。

## しくみ

- 参加時のハンドシェイクで、ゲームはホストの「ゲームプレイに影響する MOD」の一覧（`id-version`）を受け取っています。不一致のときのエラー画面（`NErrorPopup.Create(NetErrorInfo)`）を Harmony でフックして、その一覧を読み取ります。
- ホストもこの MOD を入れていると、ロビーを作ったときに Steam のロビー情報（`mms_mods`）へ、有効な MOD のワークショップ ID と名前を書き込みます。参加者はロビーに入った時点でそれを読みます（参加を断られても購読ボタンを出せます）。
- 設定はゲームの `SaveManager.Instance.SettingsSave.ModSettings` を変更して `SaveSettings()` で保存します。

この MOD 自体は `affects_gameplay: false` なので、片方だけが入れていても参加の妨げになりません。ホストと参加者の両方が入れると、足りない MOD の購読までできます。

## インストール

`Slay the Spire 2\mods\MultiplayerModSync\` に `MultiplayerModSync.dll` と `MultiplayerModSync.json` を置きます。

## ビルド

.NET 8 SDK があればビルドできます（ゲームは .NET 9 ですが、ゲームに同梱されている .NET 9 のライブラリを参照するので .NET 9 SDK は不要です）。

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Install
```

ゲームの場所が違う場合は `-GameDir "E:\...\Slay the Spire 2"` を付けます。`dist\` に配布用 ZIP ができます。
