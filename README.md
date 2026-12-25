# Marller's Shake'n'Launch

A lightweight Windows launcher you open by shaking the mouse pointer along the screen edge.

画面の端でマウスを左右に振ると開く、軽量なWindows用ランチャーです。アプリ、ファイル、フォルダーをタブに分けて登録し、いつもの道具にすばやくアクセスできます。

## デモ / Demo

![Marller's Shake'n'Launch: マウスを振って開く、アプリを起動する、タブを切り替える](media/shake-n-launch-demo.gif)

## ダウンロード / Download

[Releases](../../releases) から Windows x64 用ZIPをダウンロードしてください。すべて展開し、`Marller's Shake'n'Launch.exe` を実行します。.NETランタイムは同梱しています。

Download the Windows x64 ZIP from [Releases](../../releases). Extract the entire ZIP and run `Marller's Shake'n'Launch.exe`. The .NET runtime is included.

## 使い方 / Quick start

1. マウスを画面上端に当てて左右に振ります。オプションのジェスチャー設定で下端・両方にも変更できます。 / Touch the top edge and shake sideways. Choose bottom or both edges in Options > Gestures.
2. `+` でパネルを固定し、ショートカットをドロップ。または「スタートメニューから選ぶ…」でアプリを登録。終わったら `✓`。 / Press `+` to keep the panel open, drop shortcuts or choose from Start menu, then press `✓`.
3. タブはクリックかホイールで切り替えられます。 / Click a tab or use the mouse wheel to switch tabs.
4. 登録アイコンの右クリック削除や編集モードのDeleteで、登録だけを削除します。 / Right-click Remove or press Delete on selected entries in edit mode. Original files are not deleted.

スタートメニューからの直接ドラッグ＆ドロップができない環境では、アプリ選択機能を使ってください。 / Direct drag-and-drop from the Windows Start menu may not work; use the installed-app picker instead.

表示言語 / Languages: 日本語・English・简体中文・繁體中文

## ソースコード / Source code

v1.4.1のソースコードを安全性の確認・技術レビューのために公開しています。オープンソースライセンスではありません。詳細は [公開条件とビルド手順](SOURCE-REVIEW.md) をご覧ください。ソースから再ビルドしたDLLとEXEが配布ZIPのファイルとSHA-256で一致することを確認済みです。

The v1.4.1 source is available for inspection and security review in [src/](src/) and [tests/](tests/). See [source review terms, build instructions and SHA-256 checksums](SOURCE-REVIEW.md). This is source-available for review, not an open-source license. The rebuilt DLL and EXE were verified byte-for-byte against the official v1.4.1 release ZIP.

## 支援 / Support

気に入ったら、[Ko-fiでコーラ1杯分の応援](https://ko-fi.com/marller)も歓迎です。支援は任意です。

If the launcher is useful to you, you can [buy me a Coke on Ko-fi](https://ko-fi.com/marller). Support is entirely optional.
