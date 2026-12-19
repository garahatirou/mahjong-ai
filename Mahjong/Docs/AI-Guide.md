# 麻雀AI 開発者マニュアル

自作AIで付属AIの3席に挑戦するための手引きです。最初の目標は、**ポンはするがチーはしないAI** を作り、同じ局面で改造前後の違いを確かめることです。

Windows 版 Mahjong ／ JSON Lines v1 ／ riichi-options-v6

## 1. まず1席を動かす

この手順では、`Mahjong.sln` と `Config` があるフォルダーを **Mahjong フォルダー** と呼びます。PowerShell のコマンドはすべてそこから実行してください。Python・JavaScript・C# のうち、使う言語の手順だけを実行します。

| 開発言語 | 必要な環境 | 最初に開くファイル |
| --- | --- | --- |
| Python | Python 3.7以降。追加パッケージ不要 | [strategy.py](../Mahjong.BasicAI.Python/strategy.py) |
| JavaScript | Node.js。付属版は CommonJS。追加パッケージ不要 | [strategy.js](../Mahjong.BasicAI.JS/strategy.js) |
| C# | .NET 10 SDK | [Program.cs](../Mahjong.BasicAI/Program.cs) |

対局用のEXEがない場合は、.NET 10 SDK を用意して次を実行します。ビルド前に起動中の対局アプリを閉じてください。

```powershell
dotnet build Mahjong.sln -c Release -m:1
```

1. [Mahjong.Gui.exe](../Mahjong.Gui/bin/Release/net10.0-windows/Mahjong.Gui.exe) を起動し、「プレイヤー設定」で東家を「外部モジュール」にします。残る3席は「付属AI」にします。
2. 上の「参照…」から下表の起動ファイルを選び、名前を「試作AI」にします。スクリプトを選んで環境が未検出なら、下の「参照…」で `python.exe` または `node.exe` を指定します。
3. 「接続テスト」を押します。**正常応答（2回）** が出たら「閉じる」を押します。設定を保存せずに繰り返せます。
4. 「対局設定」で高速・1半荘を選び、「牌譜の出力先」に既存のフォルダーを指定します。「対局開始」で設定が保存されます。初回はルールを変更せず、最終結果が出るまで確認してください。

| 選択する起動ファイル | 起動引数 |
| --- | --- |
| [Mahjong.BasicAI.Python/player.py](../Mahjong.BasicAI.Python/player.py) | 空欄 |
| [Mahjong.BasicAI.JS/player.js](../Mahjong.BasicAI.JS/player.js) | 空欄 |
| [Mahjong.BasicAI/bin/Release/net10.0/Mahjong.BasicAI.exe](../Mahjong.BasicAI/bin/Release/net10.0/Mahjong.BasicAI.exe) | 1行目に `--config`、2行目に `Config/basic.json` |

「参照…」には起動ファイルを指定します。思考を担当する strategy ファイルは起動ファイルから読み込まれます。引数は空白を含んでも1行に1個とし、引用符を付けません。スクリプトのパスを引数に重ねて入れる必要はありません。

## 2. 自分用のAIを作る

付属AIを比較相手として残すため、次のうち1つを選んでコピーします。以下は初回用です。すでに同名のフォルダーがある場合は別名にしてください。

### Python

```powershell
Copy-Item Mahjong.BasicAI.Python MyBotPy -Recurse
```

編集は `MyBotPy/strategy.py`、GUIでの指定は `MyBotPy/player.py` です。通信は player、シャンテン数や有効牌の計算は mahjong が担当します。

### JavaScript

```powershell
Copy-Item Mahjong.BasicAI.JS MyBotJS -Recurse
```

編集は `MyBotJS/strategy.js`、GUIでの指定は `MyBotJS/player.js` です。自作する場合は `.mjs` と `.cjs` も選択できます。

### C#

```powershell
New-Item -ItemType Directory MyBotCs
Copy-Item Mahjong.BasicAI/Program.cs MyBotCs/
Copy-Item Mahjong.BasicAI/Mahjong.BasicAI.csproj MyBotCs/MyBotCs.csproj
dotnet build MyBotCs/MyBotCs.csproj -c Release -m:1 -p:UseSharedCompilation=false
```

`MyBotCs` は `Mahjong.Core`、`Mahjong.Protocol` と同じ階層に置きます。`MyBotCs/Program.cs` を変更するたびに最後のビルドを実行してください。GUIには `MyBotCs/bin/Release/net10.0/MyBotCs.exe` と、先ほどの2行の引数を指定します。実行時は出力フォルダー内のDLL・JSONも必要です。

### 設定だけで試す場合

[Config/basic.json](../Config/basic.json) をコピーし、コピー先だけを編集します。例として [守備の重みを上げた設定](Examples/defense.json) は `defense_weight` を3から12に変更しています。これを試す場合は全言語とも起動引数を次の2行にします。

```text
--config
Docs/Examples/defense.json
```

| strategy の項目 | 付属値 | 使い方 |
| --- | --- | --- |
| shanten_weight | 100 | 大きいほどシャンテン数を減らすことを優先 |
| effective_tiles_weight | 10 | 有効牌の未確認枚数を評価 |
| score_weight | 5 | ドラや赤五を切るときの減点に使用 |
| defense_weight | 3 | 立直者の河にある牌を切るときの加点に使用 |
| riichi_enabled | true | 立直できるときに立直候補を優先 |
| call_enabled | true | チー・ポン・大明槓を検討 |
| kan_enabled | true | 暗槓・加槓・大明槓を検討。大明槓には call_enabled も必要 |

重みは整数、スイッチは JSON の `true` または `false` で指定します。付属AIの打牌評価は次の計算です。最高点が同じなら先に並んだ候補を採用します。

```text
評価値 = −シャンテン数 × shanten_weight
       + 有効牌の未確認枚数 ÷ 34 × effective_tiles_weight
       − 切る牌のドラ枚数 × score_weight × ロン時の期待倍率
       + 立直者に対する現物の評価 × defense_weight
```

赤五と通常ドラは重複して数えます。現物の評価は、その牌を河に捨てた立直者ごとの支払い倍率の合計です。割れ目なしなら1人につき1です。たとえば他の条件が同じで有効牌が4枚少なくても、立直者1人の現物なら初期値で約1.82点有利になります（3 − 4 ÷ 34 × 10）。この評価は手の強さや勝率の保証ではありません。

## 3. 8局面で動作を確認する

[練習入力](Examples/practice.jsonl) はシード100の実戦で席0に届いた `match_start` と8件の判断要求です。各行は独立した判断の練習用です。途中の通知は省いており、選択を変えても後続の問題は変化しません。過去のイベントを記憶するAIは実際の対局でもテストしてください。

コピー直後のAIに、使う言語のコマンドで練習入力を渡します。Pythonのコマンド名が使えない場合は `python` の部分を `& "実際のpython.exeのフルパス"` に置き換えます。

### Pythonで確認

```powershell
Get-Content Docs/Examples/practice.jsonl | python -u MyBotPy/player.py
```

### JavaScriptで確認

```powershell
Get-Content Docs/Examples/practice.jsonl | node MyBotJS/player.js
```

### C#で確認

```powershell
Get-Content Docs/Examples/practice.jsonl | & .\MyBotCs\bin\Release\net10.0\MyBotCs.exe --config Config/basic.json
```

8行の応答が出れば、[付属AIの出力例](Examples/expected.jsonl) と ID を比較します。JSONのキーの順序や空白は問いません。以下は付属設定での選択例です。別の合法手を選ぶAIも対局できます。

| request_id | 判断すること | 付属AIの選択 | action_id |
| --- | --- | --- | --- |
| 1 | 東1局、二索をツモ | 北を切る | 10 |
| 3 | 發が出た | ポン | 1 |
| 4 | ポン直後 | 一萬を切る | 4 |
| 32 | ツモ和了できる | ツモ | 1 |
| 52 | 五索が出た | チー | 1 |
| 316 | 他家の立直に対して自席も聴牌 | 一萬を切って立直 | 13 |
| 320 | 五筒で和了できる | ロン | 1 |
| 504 | 中が4枚そろった | 暗槓 | 1 |

## 4. チーだけを見送る

チーの候補を鳴きの評価対象から外します。これなら同じ捨牌にポンやロンも可能なとき、その選択肢を残せます。以下の**該当する1行を置き換え**、前後の字下げを合わせてください。

### Pythonの変更

`MyBotPy/strategy.py` の `choose_call` で、`if call["action"] not in` から始まる行を次の行に置き換えます。直後の `continue` は残します。

```python
        if call["action"] not in ("pon", "daiminkan"):
```

### JavaScriptの変更

`MyBotJS/strategy.js` の `chooseCall` で、`["chi", "pon", "daiminkan"]` を含む行を次の行に置き換えます。

```javascript
        if (!["pon", "daiminkan"].includes(call.action)) continue;
```

### C#の変更

`MyBotCs/Program.cs` の `ChooseCall` で、`foreach (var call in actions.Where` から始まる行を次の行に置き換え、再ビルドします。

```csharp
    foreach (var call in actions.Where(a => a.action is "pon" or "daiminkan"))
```

### 改造後の確認

3章のコマンドを再実行します。要求52の応答だけが次のように変わり、要求3では引き続きポンを選びます。

```json
{"type":"action_response","request_id":52,"action_id":2}
```

要求52では候補2が `pass` です。ほかの要求では同じ番号が別の行動を指すため、IDをコードに固定しないでください。GUIの起動ファイルをコピー先に変更し、「全席テスト」から実戦へ進みます。

## 5. 自作AIの通信と判断

1席につき1プロセスが1半荘を担当します。標準入力をUTF-8で1行ずつ読み、**action_request のときだけ、標準出力にJSONを1行返してフラッシュ**します。ホストが実際に送る行は途中で改行されません。

| 受け取る type | AIが行う処理 | 返信 |
| --- | --- | --- |
| match_start | 自席 seat、rules、ruleset、開始点を確認 | なし |
| round_start | 配牌を確認し、前局だけの記録を消す | なし |
| event | draw、discard、riichi、meld、dora などを記録 | なし |
| action_request | state と legal_actions を読み、候補を1つ選ぶ | 1行 |
| round_end | 得点と局結果を記録 | なし |
| match_end | completed または aborted を確認して終了 | なし |

入力が終端に達した場合も終了します。接続テスト成功時は2回の応答確認後に `status: aborted`、`reason: 接続テスト完了` で終了します。

### 3種類のIDを区別する

練習入力の最初の判断を例にします。読みやすくするため、下の抜粋は手牌や候補の一部だけを示しています。

```json
{
  "type": "action_request",
  "request_id": 1,
  "phase": "draw",
  "state": {
    "self": {
      "seat": 0,
      "hand": [{"id":9,"code":"4z"}],
      "drawn_tile": {"id":52,"code":"2s"}
    }
  },
  "legal_actions": [
    {"id":10,"action":"discard","tile_id":9,"tsumogiri":false}
  ]
}
```

北を切る場合は次の1行を返します。

```json
{"type":"action_response","request_id":1,"action_id":10}
```

- `request_id` は受け取った要求番号をそのまま返します。他席の要求もあるので連番とは限りません。
- `action_id` は今回選んだ `legal_actions` の要素の `id` です。毎回選び直します。
- `tile_id` は手牌またはツモ牌にある個々の牌の識別子です。例では9番が北です。応答には候補番号10を使います。手牌の配列添字と牌IDは一致するとは限りません。

### 判断のタイミング

| phase | 確認点 |
| --- | --- |
| draw | self.hand と self.drawn_tile を合わせて検討。ツモ・立直・槓・九種九牌も候補を確認 |
| reaction | state.target が他家の捨牌。ロンや鳴きを見送る場合も pass を選択して返信 |
| after_call | チー・ポン直後の打牌。drawn_tile は null。食い替え制限を反映した候補から選択 |
| chankan | 槓の宣言に対する判断。ロンまたは pass を選択 |

立直は `riichi` の候補が打牌を含みます。別途打牌を送る必要はありません。チーやポンは同じ牌に複数候補があり得ます。`tile_ids` を見て使用牌を確認し、成立は `meld` 通知で判断します。優先される他家の行動があると自分の申告が通らないことがあります。

## 6. 卓上情報の読み方

牌コードは萬子・筒子・索子の順に `m`、`p`、`s`。赤五は `0m`、`0p`、`0s` です。字牌は `1z` から `7z` まで順に東・南・西・北・白・發・中です。

| state 内の項目 | 判断への使い方 |
| --- | --- |
| round.wind / number / dealer_seat | 場風・局番号・親を確認。席IDは0～3で固定。親は局によって移動 |
| round.honba / riichi_sticks | 本場と供託の本数 |
| self.hand / drawn_tile / furiten.active | 自分の手牌・今回のツモ・フリテン |
| players[].score / concealed_count | 各席の点数と手牌枚数 |
| players[].river / melds | 河と副露。river[].called が true なら副露と二重に数えない |
| players[].riichi_pending / riichi | 宣言牌への応答待ちと立直成立を区別 |
| wall.live_tiles_remaining / rinshan_draws_remaining | 通常山の残りと嶺上ツモ可能回数 |
| dora.indicators / tiles | 表示牌と実際のドラ。最初の練習問題では四萬表示でドラは五萬 |
| unseen_tile_counts | 自分に見えていない34種の枚数。通常の五のキーに赤五も含む |
| wareme.enabled / seat / multiplier | 割れ目の有無・対象席・現在の倍率 |

**未確認枚数は山に残っている枚数の上限です。** たとえば最初の問題では `unseen_tile_counts["5m"]` が4です。他家の手牌や王牌にある可能性もあり、4枚ともツモれるとは限りません。他家の手牌内容、牌山の順序、未公開の裏ドラは判断時に届きません。観戦画面と牌譜には非公開情報も含まれるため、対局中の判断には席別の入力を使います。

ローカルルールは `match_start.rules` で確認し、最終的にホストが提示した候補から選びます。[通信仕様](Protocol.md)にフリテン・各種槓・局結果の詳細、[対局ルール](Rules.md)に各設定の数値と意味があります。

## 7. 接続できないとき

「接続テスト」は選んだ席だけ、「全席テスト」は人間を除く各席を並行して検査します。表示時間は起動から正常な2応答までの合計です。付属設定の応答期限は各通信5秒で、要求の場合は送信と応答受信を合わせた時間です。接続テストに合格したら、鳴きや立直を含む実際の半荘でも確認します。

| 症状・障害コード | 最初に確認すること |
| --- | --- |
| 起動失敗 / startup | ファイルの場所、Python・Node.jsの実行ファイル、EXEの付属DLL |
| 応答前に終了 / exit | 表示された標準エラー、構文、読み込む設定ファイル、C#版の2行の引数 |
| timeout | 入力待ちの重複、出力のフラッシュ、探索時間。時間切れ前に選べる合法手を用意 |
| invalid_utf8 / invalid_json | UTF-8の1行JSON。起動メッセージ、空行、デバッグ表示、重複キーを除去 |
| invalid_response | type は action_response。2つのIDは引用符のない整数 |
| request_mismatch | 通知にも返信していないか、同じ要求に2行出していないか |
| illegal_action | 今回の候補の id を選んだか。牌IDや前回の候補番号を使っていないか |

診断出力は標準エラーに送ります。接続テストで失敗した場合、取得できた末尾の最大500文字が画面に表示されます。

| 言語 | 判断関数内で要求番号を記録する例 |
| --- | --- |
| Python | ファイル先頭で `import sys` を追加し、`print(request["request_id"], file=sys.stderr)` |
| JavaScript | `console.error(request.request_id);` |
| C# | `Console.Error.WriteLine(request.request_id);` |

`mode` が `test` のときは障害で対局を中断します。`match` ではホストが当該席の残りの判断を代行し、障害席が9,000点を支払い、他の3席に3,000点ずつ加算します。接続テストは実際にプログラムを起動します。信頼できるモジュールを指定してください。

## 8. 対局を振り返る

GUIで「牌譜の出力先」を空欄や存在しないフォルダーにすると牌譜は残りません。以下は `Replays` に出力した場合の例です。最新ファイルが目的の対局か確認してから再生してください。

```powershell
$log = (Get-ChildItem Replays -Filter *.jsonl | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
dotnet run --project Mahjong.Host -c Release --no-build -- --replay "$log" --summary
```

`--summary` を `--step` に変えると、Enter で次へ、B で戻る、N で次局、Q で終了できます。牌譜には全席の手牌や設定パスが含まれます。共有時は内容を確認してください。

**改造の効果を比べる手順**

1. ルール・対戦相手・席・初回シードをそろえ、改造前後で同じ条件を作ります。比較用の設定は `Config/gui.json` を別名でコピーします。
2. たとえばコピー先を `Config/trial.json` にした場合、次のコマンドでシード100の1半荘を実行できます。コンソール比較では全4席をAIにしてください。

```powershell
dotnet run --project Mahjong.Host -c Release --no-build -- Config/trial.json 100
```

3. 同じシードでも鳴きや槓でツモ順が変わります。最初に判断が分かれた局面を調べ、複数のシードと席順で平均順位・和了数・放銃数を比べてください。局面だけを固定する場合は3章の練習入力を使います。

### 対局前のチェックリスト

- コピーした自分のAIを選び、実行環境・引数・プレイヤー名を確認した。
- 8つの練習問題で応答の数と選択理由を確認した。
- 全席テストに合格し、1半荘を最後までプレイできた。
- 別のPCに移す場合は、必要なソース・設定・実行環境やDLLをそろえ、移動先でも接続テストを実行した。

[起動環境の検出と混成対局](ScriptAI.md) ／ [通信フィールド](Protocol.md) ／ [牌譜の再生と検証](Replay.md) ／ [プロジェクトREADME](../README.md)
