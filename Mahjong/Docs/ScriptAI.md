# Python・JavaScriptで付属AIを改造する

[AI開発者マニュアル](AI-Guide.md)では、Python・JavaScript・C# のコピー手順とチーだけを見送る改造例を解説する。[HTML版の練習問題](AI-Guide.html#lab)では合法手を選び、応答のJSONを確認できる。

## 外部モジュールを選ぶ

「プレイヤー設定」で対象席を「外部モジュール」にし、上の「参照…」から次のファイルを選ぶ。起動引数は空欄でよい。

| 言語 | 起動ファイル | 思考ロジック | 牌の計算 |
| --- | --- | --- | --- |
| Python 3.7以降 | [player.py](../Mahjong.BasicAI.Python/player.py) | [strategy.py](../Mahjong.BasicAI.Python/strategy.py) | [mahjong.py](../Mahjong.BasicAI.Python/mahjong.py) |
| JavaScript（Node.js） | [player.js](../Mahjong.BasicAI.JS/player.js) | [strategy.js](../Mahjong.BasicAI.JS/strategy.js) | [mahjong.js](../Mahjong.BasicAI.JS/mahjong.js) |

外部パッケージは不要。Python 3.7.3 と Node.js 26.13.0 で動作確認。実行環境は各自のPCにインストール済みのものを使用する。モジュールはPC上で通常のプログラムとして動くため、信頼できるものだけを選ぶ。

下の実行ファイル欄が空欄なら、ホストは PATH 上の python.exe、python3.exe、py.exe または node.exe を探す。WindowsApps 直下の python.exe と python3.exe はストアへのショートカットを避けるため除外する。Windows の py.exe、ユーザーフォルダーや Program Files 直下の Anaconda3・Miniconda3、Program Files 内の nodejs も検索する。検出できない場合や仮想環境を使う場合は下の「参照…」で実行ファイルを指定する。対局開始時に席ごとに保存される。

## 接続テスト

「プレイヤー設定」の「接続テスト」は選んだ席だけ、「全席テスト」は人間以外の各席を並行して検査する。付属AI・外部EXE・Python・JavaScriptのいずれでも使用できる。未保存のモジュール、引数、実行環境とルールを使う。

- 成功時は起動から2回目の正常応答までの合計時間を表示する。応答期限は通信ごとに対局と同じ値を使う。付属設定は5秒。
- 起動失敗ではモジュールと実行環境の場所を確認する。応答前の終了や通信エラーでは、取得できた標準エラー出力の末尾（最大500文字）も表示する。
- JSONやIDのエラーでは、UTF-8で1行につき1応答を返し、要求の request_id と合法手の id を使っているか確認する。
- テストは任意。「閉じる」で編集に戻る。テスト局で確認するのは基本的な通信と合法手の選択まで。全局面での正しさや完走は別途対局で確認する。

## 最初の改造

1. 言語別のフォルダーを丸ごとコピーし、コピー先の player.py または player.js を選ぶ。
2. 付属AIの [basic.json](../Config/basic.json) をコピーする。例えば `Config/my-bot.json` の `strategy.call_enabled` を false にすると、チー・ポン・大明槓を見送る。起動引数は以下の2行にする。パスに空白があっても引用符は不要。

```text
--config
Config/my-bot.json
```

3. さらに変更する場合は strategy の choose 関数を編集する。和了を最優先し、鳴き、九種九牌、槓、立直・打牌を判断する。打牌ではシャンテン数、有効牌の残り枚数、赤五・ドラ、立直者の現物、割れ目の倍率を評価する。評価が同じなら合法手の先頭側を採用する。
4. [通信仕様](Protocol.md)に従い、必ず legal_actions に含まれる候補を返す。デバッグ出力は Python の `print(..., file=sys.stderr)` または JavaScript の `console.error(...)` を使う。応答期限は付属設定で5秒。AIは半荘中、同じプロセスで入力を読み続ける。

## 混成対局と一致テスト

Mahjong フォルダーで次を実行する。自動検出できない場合は [scripts.json](../Config/scripts.json) の該当席に `"runtime": "D:/Tools/Python/python.exe"` のように実際のパスを追加する。

```powershell
dotnet build Mahjong.sln -c Release -m:1
dotnet run --project Mahjong.Host -c Release --no-build -- Config/scripts.json 100
dotnet run --project Mahjong.Tests -c Release --no-build -- --scripts
```

一致テストの実行環境は `--scripts` の後に Python、Node.js の順で指定して上書きできる。2つのシードでそれぞれC#4席、Python4席、JavaScript4席、混成卓を実行する。設定ヘッダーを除く牌譜を全行比較し、単独再生も検証する。混成卓では .mjs・.cjs の起動と日本語や空白を含むパスも確認する。

2026年12月18日の試験では初期設定のシード100で648判断、赤五なし・喰いタンなし・席2が常時4倍のシード101で552判断が一致した。比較した局面に限る結果で、言語ごとの処理時間は異なる。
