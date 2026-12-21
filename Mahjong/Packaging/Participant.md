# Mahjong AI Kit

Windows x64 用の四人打ち麻雀AI開発キットです。ZIPをすべて展開して [Start.html](Start.html) を開いてください。対局アプリと付属AIは .NET 10 を内蔵しています。書き込み可能な場所で、フォルダー構成を保って使ってください。初回起動時に一時フォルダーへ実行用ファイルを自動展開します。

1. エクスプローラーで App 内の Mahjong.Gui.exe を起動します。
2. 「プレイヤー設定」で自分の席を「外部モジュール」にします。まずは他の3席を「付属AI」のままにします。
3. 下表の起動ファイルを指定します。Python・JavaScriptでは実行環境が未検出なら下の参照ボタンで python.exe または node.exe を選びます。
4. 「全席テスト」で正常応答を確認し、「対局設定」で高速・1半荘にして「対局開始」を押します。画面の設定は開始時に Config/gui.json に保存されます。

| 言語 | 編集する場所 | 起動ファイル |
| --- | --- | --- |
| Python 3.7以降 | MyBotPy/strategy.py | MyBotPy/player.py |
| JavaScript（Node.js） | MyBotJS/strategy.js | MyBotJS/player.js |
| C#（.NET 10 SDK） | MyBotCs/Program.cs | MyBotCs/bin/Release/net10.0/MyBotCs.exe |

Python と JavaScript は標準の設定なら引数なし。C# は下記のコマンドでビルド後、起動引数に1行目 `--config`、2行目 `Config/basic.json` を指定します。PowerShell の作業場所は Start.html のあるフォルダーです。

```powershell
dotnet build MyBotCs/MyBotCs.csproj -c Release -m:1 -p:UseSharedCompilation=false
```

設定の重みを変更する場合は Config/my-bot.json を編集し、言語を問わず起動引数を `--config` と `Config/my-bot.json` の2行にします。Config/basic.json は比較相手と共用する初期設定です。

## 資料

- [改造手順と練習問題](Docs/AI-Guide.html) ／ [テキスト版](Docs/AI-Guide.md)
- [通信仕様](Docs/Protocol.md) ／ [対局ルール](Docs/Rules.md) ／ [牌譜の再生](Docs/Replay.md)
- [Python・Node.jsの起動設定](Docs/ScriptAI.md)
- [.NET ライセンス](Runtime/LICENSE.txt) ／ [第三者通知](Runtime/ThirdPartyNotices.txt)

対局はテストモードで、応答期限は1通信5秒です。Replays に対局の牌譜を保存します。AIは通常のプログラムとして動作するため、信頼できるモジュールを選んでください。自作AIを渡すときは使用言語・必要な環境・起動ファイル・引数を添え、自分の設定や牌譜、PC固有の絶対パスを含めないよう確認してください。
