局結果画面でドラ表示牌と裏ドラ表示牌を上下に並べて確認できるようになりました。

## ダウンロード

- **[通常版](https://github.com/garahatirou/mahjong-ai/releases/download/v1.0.1/Mahjong-v1.0.1-Windows11.zip)** で対局するには、展開後に `Mahjong.exe` を開きます。Windows 11 標準の .NET Framework 4.8 以降で動作し、付属AIの利用に追加インストールは不要です。
- **[参加者向けAI開発キット](https://github.com/garahatirou/mahjong-ai/releases/download/v1.0.1/Mahjong-AI-Kit-v1.0.1-Windows11.zip)** には同じ本体、Python・JavaScript・C# のサンプル、開発マニュアルと練習問題が入っています。フォルダー構成を保ったまますべて展開し、`Mahjong-AI-Kit/Start.html` を開いてください。開発言語に応じて Python 3、Node.js、.NET 10 SDK のいずれかを用意してください。

どちらか一方を、書き込み可能な新しいフォルダーに展開してください。旧版の設定や牌譜は元のフォルダーに残しておけます。

## 局結果画面の変更

- 左側の上段にドラ表示牌、下段に裏ドラ表示牌を各5枚分表示します。槓で増えた表示牌も含み、未公開の牌は伏せます。
- リーチ和了者がいる場合に裏ドラ表示牌を公開します。複数ロンの場合も表示は共通です。
- AI通信と牌譜の形式は従来どおりです。動作確認用の Check.zip は今回から開発者用に限定します。

## ZIPのSHA-256

| ファイル名 | SHA-256 |
| --- | --- |
| Mahjong-v1.0.1-Windows11.zip | `037960D3C38F345575D5E2B1A3928F29B6F624312F45AC38DF7AE5742D6ACEE6` |
| Mahjong-AI-Kit-v1.0.1-Windows11.zip | `8D89A7279686180B9E0003D1E3AD6295BEEA33F06B45127CDF4E1DD9276CE867` |
