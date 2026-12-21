Windows 11 向けの四人打ち麻雀を、単一EXEの正式版として公開します。Windows 標準の .NET Framework 4.8 以降を使用します。付属AIで遊ぶ場合、.NET 10 や Python、Node.js の追加インストールは不要です。

## ダウンロードと起動

- **[通常版](https://github.com/garahatirou/mahjong-ai/releases/download/v1.0.0/Mahjong-v1.0.0-Windows11.zip)** を書き込み可能な新しいフォルダーに展開し、`Mahjong.exe` を開きます。対局設定画面で F1 を押すと、説明書とライセンスを確認できます。
- [動作確認キット](https://github.com/garahatirou/mahjong-ai/releases/download/v1.0.0/Mahjong-v1.0.0-Windows11-Check.zip) は別のPCで起動を確認する場合に使用します。通常版と同じ本体を含み、`Windows11Check.exe` で2半荘を自動実行して検査結果を保存します。

試用版をお使いの場合は、以前の設定と牌譜を残したまま別フォルダーに展開してください。

## 主な機能

- 初期設定は付属AI 4席です。各席に付属AI、StrongAI、外部AIを指定でき、人間も1席まで参加できます。
- ローカルルール、連続対局の半荘数、進行速度、効果音や発声を設定できます。
- 外部AIは EXE、Python 3、JavaScript（Node.js）に対応します。スクリプトには対応する実行環境が必要です。信頼できるモジュールだけを使用し、「本番」をオフにして「全席テスト」で接続を確認してください。

## ZIPのSHA-256

| ファイル名 | SHA-256 |
| --- | --- |
| Mahjong-v1.0.0-Windows11.zip | `9926AE7E609FB443676F41BE26AB675A64FD722995C3B7154D612FA5B6E1BEBD` |
| Mahjong-v1.0.0-Windows11-Check.zip | `616B45D83A525B148FE3A4A31CB2F1D16142DF41F78F8EECF2FBFF752093391E` |
