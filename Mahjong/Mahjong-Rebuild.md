# 四人打ち麻雀AI大会アプリ　基本仕様・入出力フォーマット

対象は Mahjong v1.0.1 の基本動作と JSON Lines v1（riichi-options-v6）。このMDを単独で別のPCの生成AIに渡せる。プレイヤーだけを作る場合は第3・4・7章を参照する。

## 共通の必須条件　外部サーバーへの接続禁止

- **ホストとプレイヤーモジュールの双方に対し、外部サーバーへの接続を禁止する。** インターネット上のサービス、社内LAN上のサーバー、他のPCを含む。起動から終了まで、接続テスト、対局、結果保存、牌譜再生のすべてを対局PC内で完結させる。更新確認やログ送信のための接続も禁止する。
- **プレイヤーモジュールは、ネットワーク越しに情報やファイルを参照してはならない。** 読み取り専用でも禁止する。外部AIのAPI、リモートデータベース、共有フォルダー、NAS、ネットワークドライブなどが該当する。別のプログラムを経由した間接的な参照も禁止する。
- ホストとモジュールは同じPC上で動作し、対局情報と応答は標準入力・標準出力のJSON Linesでやり取りする。モジュールが使用する設定、辞書、学習済みモデルなどは、事前に対局PCのローカルストレージに用意する。

## 1. 生成AIへの依頼文

**アプリを作る場合**

> ホストと各プレイヤーモジュールは外部サーバーへの接続を禁止し、モジュールによるネットワーク越しの参照も禁止してください。すべての機能をオフラインで動作させてください。
>
> この仕様書を使い、Windowsで動く日本語の四人打ち麻雀アプリを作ってください。外部プレイヤー4席または人間1席とAI3席で東南戦を行い、観戦、結果集計、牌譜の保存と再生に対応してください。既存プレイヤーを変更せず接続できるよう、起動方法、標準入出力、設定・通信・牌譜のJSON形式を守ってください。第3章のサンプルで動作を確認し、起動方法とテスト結果を添えてください。

**プレイヤーだけを作る場合**

> 外部サーバーへの接続と、ネットワーク越しの参照は禁止です。ホストから標準入力で受け取る情報と、対局PC内に用意したデータだけで判断してください。
>
> 第3章のサンプルを参考に、既存アプリに登録できる外部プレイヤーを作ってください。第4章の入力を読み、legal_actions の中から1件を選んで応答してください。起動ファイル、必要な実行環境、登録例、通信テストの結果を添えてください。

**互換性の範囲**　JSONのキー、型、単位、列挙値、通知の順序、自席から見える情報を守る。開発言語、画面デザイン、AIの強さ、候補の並べ方、同じシードでの配牌や最終順位は自由。牌譜の形式と、異なる実装間での乱数・裁定の完全再現は別の要件として扱う。

## 2. 基本動作

### 設定と対局

- 起動時に4席の名前、担当、外部ファイル、実行環境、引数を設定。引数は1行1個。初期状態はAI4席。各席と全席の接続テストを用意し、テスト結果は成績に含めない。
- ルール、速度、連続半荘数、結果画面の待ち時間、記録先を設定。開始時に保存する。主催者モードでは設定を開くたび本番ON。リハーサルはOFF。開始時に選んだ席とルールはシリーズ中固定。
- 席IDは初期の東南西北を0～3に固定し、局ごとに親と席風を更新する。ホストが山、配牌、手番、合法手、競合、得点を管理する。各AIは半荘ごとに独立したプロセスで起動し、局をまたいで維持する。
- 卓には局、本場、供託、残り枚数、ドラ表示牌、各席の名前、風、点数、手番、河、副露、立直状態を表示。人間席では牌を選択して打牌を確定でき、リーチや鳴きは合法な候補だけを選べる。中断は確認してから設定へ戻る。
- 局結果に和了者、手牌、役、翻符、点数移動、流局理由を表示。表・裏のドラ表示牌を各5枠で示し、立直和了者がいるときだけ裏を公開。半荘終了時は順位、持点、ポイント、累計を表示。

未設定の1席を時間無制限の人間席にする。ホストが手牌・卓・合法手を提示し、CLIでは番号、GUIでは牌画像やボタンで選ぶ。2席以上未設定なら設定エラー。GUIは人間席を下に置き、他家は公開情報だけを表示する。全席AIの場合は席0を下に置き、観戦画面に4席の手牌を表示する。各モジュールへの通信は従来どおり席別とする。

起動失敗、異常終了、期限超過、不正JSON、要求ID不一致、候補外応答は test で中断し原因・席を表示して牌譜保存。match では障害席ごとに一度だけ他家へ各3000点支払い。起動障害は配牌前、局中障害は局精算後、終局判定前に適用。以後ホストが和了優先、鳴き見送り、ツモ切り優先、不可なら固定順打牌で代行。

GUIではシリーズの半荘数を正の整数で指定する（初期値1）。指定数に達した最終結果で停止する。局結果と最終結果の待ち時間はそれぞれ手動・1・5・10秒。席別の通算ポイント、各順位の回数、和了数、放銃数、鳴き数を完走した半荘だけから集計する。途中流局は卓全体の回数を、飛ばした人数・トビ回数・トビ賞の収支は席ごとに記録する。複数ロンは各和了者に1回、放銃者には1回。槍槓も放銃に含める。鳴きはチー・ポン・大明槓で1回、暗槓・加槓は加算しない。割れ目の局数と追加収支を席別に集計する。本場・供託を除き、最高受取点は倍率適用後、最高得点の手は適用前の和了点で比較し、同点なら先の手を採用する。流し満貫は流局として扱う。中断後は初期設定画面へ戻る。牌譜の有無は集計に影響しない。

音量・効果音・発声は対局と別に Config/sound.json に保存する。高速時は消音。

~~~json
{"Enabled":true,"Volume":60,"Voice":true}
~~~

### 主催者の記録

保存先は必須。指定先／本番またはリハーサル／日時と一意の接尾辞／の下に settings.json と半荘別牌譜を置く。完走ごとに 成績-0001.csv から連番でUTF-8 BOM付きの累計スナップショットを新規保存。累計pt降順、同点は席順で同順位。CSVの席番号だけ1始まり。名前とファイル名は引用符で囲み、内部の引用符を二重化する。改行・タブは空白に置き換え、数式と解釈される先頭文字には単一引用符を付ける。別卓の統合・席替えは手動。

~~~text
区分,半荘,予定半荘数,累計順位,席番号,プレイヤー,今回順位,終了点,今回pt,累計pt,1位数,2位数,3位数,4位数,累計和了,累計放銃,累計副露,最高和了点,シード,牌譜
~~~

## 3. 設定とプレイヤーモジュール

### Config/settings.json と Config/gui.json

初期設定と前回のGUI設定は同じ形式。次の例では、後述のPythonサンプルを4プロセスで起動する。rules を省略したときの全項目は第4章の match_start.rules を参照。

~~~json
{
  "mode": "test",
  "response_timeout_ms": 5000,
  "players": [
    {
      "seat": 0,
      "module": "Players/MyBot/player.py"
    },
    {
      "seat": 1,
      "module": "Players/MyBot/player.py"
    },
    {
      "seat": 2,
      "module": "Players/MyBot/player.py"
    },
    {
      "seat": 3,
      "module": "Players/MyBot/player.py"
    }
  ],
  "play_speed": "standard",
  "series_length": 1,
  "replay_directory": "Replays",
  "round_result_seconds": 0,
  "final_result_seconds": 0
}
~~~

- 必須は mode（test／match）、response_timeout_ms（正の整数、ミリ秒）、players。席は整数0～3で一意。module が空・null・空白の席は人間。3件なら欠番を人間として補う。AIは3席以上。name は表示名、runtime はスクリプト実行用EXE。両方とも省略可、null時は保存時にキーを省く。arguments は文字列配列、未指定・nullなら引数なし。
- play_speed は standard／medium／fast、series_length は1以上。結果秒数の0は手動。

### AIを実装して登録する

モジュール本体と依存ファイルは対局PC内に置く。外部サーバーへの接続やネットワーク越しの参照を行うライブラリ・補助プログラムを使用しない。以下の「接続テスト」は同じPC上での標準入出力の確認を指す。

1. 次の最小例を Players/MyBot/player.py にUTF-8で保存。Python 3で動く。自席状態は毎回の要求から再取得できる。通知を記憶する戦略では round_start で局用メモリを消す。
2. choose を差し替える。例は和了→見送り→ツモ切り→打牌→先頭候補。選んだ候補の id を応答する。標準ライブラリだけで動く。戦略を変える場合は choose の中だけを変更すればよい。
3. GUIの外部モジュールでファイルを選ぶか、設定の1席を下記の例に置き換える。接続テスト→testで完走→本番の順で確認する。配布時は依存ファイル、設定、必要ランタイム、起動引数を添え、フォルダー単位で渡す。ZIPは展開してから選択する。

~~~python
import json
import sys

def choose(req):
    actions = req["legal_actions"]
    for a in actions:
        if a["action"] in ("ron", "tsumo"):
            return a
    for a in actions:
        if a["action"] == "pass" or (a["action"] == "discard" and a["tsumogiri"]):
            return a
    return next((a for a in actions if a["action"] == "discard"), actions[0])

for line in sys.stdin.buffer:
    msg = json.loads(line)
    if msg["type"] == "match_end":
        break
    if msg["type"] == "action_request":
        a = choose(msg)
        print(json.dumps({"type": "action_response", "request_id": msg["request_id"],
                          "action_id": a["id"]}), flush=True)
~~~

~~~json
{"seat":0,"name":"MyBot","module":"Players/MyBot/player.py","arguments":[]}
~~~

### ほかの言語で作る場合

JavaScript は Node.js で実行する .js、.mjs、.cjs を、C#などのコンパイル言語は実行可能な .exe を登録する。どの言語も同じ形式で標準入力と標準出力を使う。自作AIの思考設定は任意。既存のBasicAIで使う Config/basic.json の例を示す。指定する場合は arguments に ["--config","Config/basic.json"] を渡す。

~~~json
{"name":"BasicAI","strategy":{"shanten_weight":100,"effective_tiles_weight":10,"score_weight":5,"defense_weight":3,"riichi_enabled":true,"call_enabled":true,"kan_enabled":true}}
~~~

## 4. JSON通信契約

要求の番号は半荘内で全席を通じて1から増える。イベント番号も独立に1から増える。席ごとに連番とは限らない。候補の id は要求内の1始まり。牌の id は局内で自席の物理牌を区別し、候補番号や配列位置とは異なる。フィールド名と列挙文字列は大文字・小文字を区別する。応答IDは符号付き32ビット整数。UTF-8 BOMなし、改行までが1件。JSON内の空白、キーの並びやUnicodeエスケープの有無には依存しない。

UTF-8、1行1オブジェクト、ログはstderr。ホストから match_start(protocol_version,seat,ruleset,rules,scores)、各局 round_start(state)、event(event_id,event_type,payload)、action_request(request_id,phase,state,legal_actions)、round_end(理由、和了者、役翻符、公開牌、移動、点数)、最後に match_end(status、順位・成績または中断理由)。要求だけに {"type":"action_response","request_id":42,"action_id":1} と応答。複数席の反応は同時点の状態で収集後に裁定。

### 外部モジュールの起動

ホスト設定の `players[].module` に実行ファイルまたはスクリプトのパスを指定する。`.py` は Python 3（`-u`、標準入出力をUTF-8に設定）、`.js`・`.mjs`・`.cjs` は Node.js で起動する。任意の `players[].runtime` には実行環境のEXEのパスを指定できる。省略時は自動検出する。`arguments` はスクリプトのパスの後ろに配列の順で渡す。相対パスの基準はホストの作業ディレクトリ。EXEの従来の引数形式も使える。起動情報はホスト側の設定と牌譜ヘッダーに保存し、他席には送信しない。

### 対局前の接続テスト

GUIからテストする場合も同じ通信形式を使う。対象の席を親にした独立した模擬局で、match_start、round_start、event、action_request を通常どおり送る。他席の選択はホストが代行する。2回の合法な応答を確認すると、match_end（status は aborted、reason は「接続テスト完了」）で終了する。各席に送る情報は対局時と同じ範囲に限る。テストの中止・障害時は終了通知が届かないことがある。

### 対局ルール

`match_start` で全席に `ruleset` と `rules` を送信する。各キーの意味は対局ルールを参照。一発オフでは `players[].ippatsu` は常に false。`riichi-options-v6` では `ron`、`bust`、`draws` に加えて `counted_yakuman`（0～3）と `double_wind_pair_fu`（2または4）、`local`（人和・大車輪系）、`wareme`（割れ目設定）を全席へ通知する。

~~~json
{"type":"match_start","protocol_version":1,"seat":0,"ruleset":"riichi-options-v6","rules":{"m_league":true,"red_fives":true,"open_tanyao":true,"ippatsu":true,"nagashi_mangan":false,"kiriage_mangan":true,"counted_yakuman":0,"double_wind_pair_fu":2,"wareme":{"mode":0,"method":0,"seat":0,"keep":false,"apply_honba":false,"apply_nagashi":false,"apply_noten":false},"local":{"renhou":0,"renhou_stack":false,"daisharin":false,"daisuurin":false,"daichikurin":false,"range":0,"value":1,"wheel_stack":true},"ron":{"mode":0,"honba":2,"share_sticks":false,"first_dealer":false,"triple_rotate":false,"triple_honba":0},"bust":{"limit":0,"minimum":0,"immediate":false,"award":0,"ron_split":0,"nagashi_split":0},"draws":{"nine":0,"threshold":9,"first":0,"four_riichi":false,"kans":0,"timing":0,"terminals":{"dealer":0,"honba":0},"discards":{"dealer":0,"honba":0},"riichi":{"dealer":0,"honba":0},"kan":{"dealer":0,"honba":0}}},"scores":[25000,25000,25000,25000]}
~~~

### 人間席

未設定の1席はCLIでは標準入力、GUIでは牌とボタンの選択で行動を決める。AIには従来どおり各プロセス専用の標準入出力で通信する。人間席は現在の `action_request` の `legal_actions` から選択する。GUIの卓の更新にはホスト内で同じ席の `state` と公開された局結果を使う。GUIのためにAIへの送信内容や牌譜形式を変えることはない。

人間の入力には `response_timeout_ms` を適用しない。誤入力は同じ要求で再入力する。CLIのQまたは入力終了、GUIの中断確認は対局全体を中断し、起動済みのAIに `match_end`（`aborted`）を送る。人間席には障害・代行・罰点を適用しない。AIの障害については通常の `test` / `match` の規定に従う。

### 応答と障害

応答の type は action_response、request_id と action_id は整数。各フィールド名は一意とし、要求1件につき1行だけ出力してフラッシュする。余分な応答を出すと次回の要求でIDの不一致が発生する。response_timeout_ms は1回の送信と、それに必要な返信を合わせた期限。通知は送信だけで完了する。

| 牌譜の fault.code | 原因 |
|---|---|
| startup | 実行ファイルが見つからないなど、起動時の失敗 |
| exit / io_error | プロセス終了・標準出力の切断 / 入出力エラー |
| timeout | 期限内に送信または応答の読み取りが完了しなかった |
| invalid_utf8 / invalid_json | UTF-8の不正 / JSONの構文エラー、空行、キー重複 |
| invalid_response | オブジェクト以外の値、メッセージ種別の不一致、IDの欠落や型違い |
| request_mismatch / illegal_action | 要求IDの不一致 / 合法手にない候補ID |

test では途中牌譜を保存し、起動済みの正常席に match_end を通知して終了コード1で停止する。status は aborted。reason、round（東1局を0とした局番号）、honba、scores、pot を含む。match では障害が起きた要求から残りの対局を代行する。event_type が penalty の通知には payload.seat（支払席）と payload.scores（移動後の全席点数）を含む。終了通知に返信は不要で、通知先の終了によって確定済みの結果を変更しない。

state は局・本場・供託・親・手番、4席の点数・立直宣言/成立・河(手出し/ツモ切り、宣言、鳴かれたか)・副露(構成、取得元)・伏せ枚数、自席手牌と今回のツモ、対象牌、通常山残数・嶺上残数、表示牌とドラ、34種の未確認枚数。配牌・ツモは本人だけ、他家暗槓は公開範囲のみ。裏ドラは立直和了時のみ公開。河と副露の同一牌は一度数える。
萬筒索は1〜9とm,p,s、赤五は0、字牌1z〜7zは東南西北白發中。未確認枚数の五は赤込み。
候補idは要求内一意。discard,riichi は牌IDとツモ切り区分、chi,pon,daiminkan は対象と使用牌ID、ankan,kakan は対象牌、他は tsumo,ron,kyuushu_kyuuhai,pass。進行通知はツモ、打牌、立直宣言・成立、副露、槓、ドラ公開、障害精算。

### フリテン・立直（共通）

state.self.furiten は自席にだけ送る。discard は自河に現在の待ちがある状態、temporary は立直前の一時的な見逃し、riichi は立直後の見逃し。いずれかが true なら active が true となり、ロン・槍槓は候補に入らない。ツモ時の discard はツモ牌を手牌に加える前の待ちで判定する。チー・ポン後は打牌が確定してから待ちを再計算する。

players[] の riichi_pending は宣言牌への応答待ち、riichi は成立済みを示す。riichi_level は0（未成立）、1（立直）、2（両立直）。ippatsu は一発の有効期間を示す。discard.riichi は宣言牌の印で、成立の判定には後続の riichi イベント（seat、level、scores、pot）を使う。

### 副露・槓

通信バージョンは1。応答は従来どおり request_id と action_id を指定する。次の索引はすべて0始まり。

| phase | 判断 | 選択肢 |
|---|---|---|
| draw | 自分の通常ツモまたは嶺上ツモ。state.rinshan で区別する | tsumo, ankan, kakan, discard, riichi, kyuushu_kyuuhai |
| reaction | state.turn_seat の捨牌 state.target への応答 | ron, chi, pon, daiminkan, pass |
| after_call | チー・ポン直後。self.drawn_tile は null | discard |
| chankan | state.pending_kan が ankan または kakan。対象は state.target | ron, pass |

実際の要求は合法手だけを含む。reaction と chankan は pass 以外に選択肢がある席だけに届く。ほかの席の選択は裁定まで公開しない。

鳴き候補の tile_ids は消費する自分の手牌ID。ツモ牌を含む場合は self.drawn_tile.id も使う。chi・pon は2枚、daiminkan は3枚、ankan は4枚、kakan は1枚。相手の捨牌は discard_index で河を参照する。kakan の meld_index は既存ポンの位置。chi・pon の forbidden は直後に切れない牌種で、五は赤を含む。

例として、上家の河の6枚目が三筒で、自分の四筒と赤五筒を使う候補を示す。

~~~json
{"id":1,"action":"chi","tile_id":null,"tsumogiri":false,"tile_ids":[2,9],"meld_index":null,"discard_index":5,"forbidden":["3p","6p"]}
~~~

players[].melds は成立順の配列。各要素は action、tiles、from_seat、discard_index を含む。取得元の river[].called は true。暗槓は取得元2項目が null で、他家には赤を通常の五にまとめて牌種だけを公開する。ポンの加槓は元の位置と取得元を維持する。未確認牌数では鳴かれた河の牌を除外して副露で一度だけ数える。槍槓確認中は公開された加槓牌1枚または暗槓牌4枚を反映する。

### イベント順序

1. 打牌の discard 通知後に反応を集め、ロンを優先する。立直成立時は riichi 通知を送る。チー・ポンは meld の後に after_call で打牌を求める。
2. 暗槓・加槓は kan_declared の後に槍槓を確認する。Mリーグ仕様では暗槓への槍槓確認を省く。和了時は槓が成立せず、そのまま round_end に進む。大明槓は元の捨牌に対するロン確認を使う。
3. 成立時に meld で seat、meld_index、meld を通知する。四槓散了を槓成立直後に判定する場合はここで round_end（reason = four_kans）。それ以外の槓は dora で追加表示牌 indicator、対応するドラ tile、通常山残数 live_tiles_remaining を送り、draw（rinshan = true）を通知する。ツモ牌は本人にだけ送る。

### 局結果
数え役満は通常役とドラの内訳を保持し、`han` に合計翻数、`fu` に符数を記録する。`yakuman` は純粋な役満の倍数なので数え役満では0となる。13翻以上の得点区分は `match_start.rules.counted_yakuman` と合計翻数から判定する。

人和によるロンも既存の `ron` 候補で応答する。人和の保証額を採用した場合、満貫は `han=5`、倍満は `han=8` とし、いずれも `fu=0` とする。通常点と保証額が同じ場合は通常の内訳に「人和（同点）」等を0翻で併記する。大車輪系をダブル役満に設定した場合、役名は1件で `yakuman` に2倍分を含める。

round_end.details は和了者ごとの配列。winner は席ID、hand は和了牌を除く手牌、last は和了牌、ura は立直和了者の裏表示牌。wait は Ryanmen、Kanchan、Penchan、Shanpon、Tanki、Kokushi、KokushiThirteen のいずれか。

yaku は name（役・ドラ名）、han（翻）、yakuman（役満か）、responsible（責任席IDまたはnull）の配列。合計の han と fu は通常役満のとき0とし、yakuman に複合倍率を入れる。数え役満は実際の翻・符を保持し、支払額を1倍役満とする。

payments は席ID順の本場込み支払額。和了者が受け取る供託本数は riichi_sticks に分ける。局全体の delta は局開始時からの差分で、局内の立直料を含む。

details[].melds に和了者の確定面子を含める。立直和了時の ura_indicators は槓裏を含む全裏表示牌で、ura は従来どおり先頭の1枚。立直していない場合はそれぞれ空配列と null。

round_end.reason は和了時に ron または tsumo、流局時は次表の値になる。dealer_repeats は終局判定前の連荘条件、pot は精算後の供託本数。tenpai は荒牌時に聴牌した席IDの配列。revealed は公開する席の seat と手牌コード配列 tiles を持つ。対象外の配列は空にする。

| reason | 裁定 | revealed |
|---|---|---|
| kyuushu_kyuuhai | 九種九牌。候補を選択すると打牌せずに終了 | 宣言者の14枚 |
| riichi_bust | 立直成立による即時トビ終了（流局に含めない） | 空 |
| four_honors | 四字連打 | 空 |
| four_same | 四同連打 | 空 |
| four_winds | 四風連打 | 空 |
| four_riichi | 四家立直 | 空 |
| triple_ron | 三家和 | 空 |
| four_kans | 四槓散了 | 空 |
| exhaustive | 荒牌流局 | 聴牌者の副露・暗槓を除く手牌 |
| nagashi_mangan | 流し満貫 | 荒牌流局と同じ |

流し満貫の支払いは nagashi 配列に成立者ごとに記録する。各項目の seat は成立者、payments は席ID順の支払額。例として親が席0、成立者が席2なら {"seat":2,"payments":[4000,2000,0,2000]}。和了者用の details は空にする。

強制九種九牌と嶺上ツモ後の四槓散了は、ツモ和了できなければ応答を求めず流局する。和了できるときは tsumo と、前者は kyuushu_kyuuhai、後者は pass を提示する。トリプルロン成立時は reason が ron で details は3件。triple_ron は三家和流局専用。

トビ終了時は match_end.bust に seats（トビ席IDの配列）、knockouts（席順の飛ばした人数）、awards（席順のトビ賞収支）を記録する。results の points に収支を反映済み。

### 割れ目（riichi-options-v6）

`match_start.rules.wareme` は対局ルールの設定値。局開始と判断要求の `state.wareme` は全席共通の抽選結果で、親が席0・出目3と4なら次のようになる。

~~~json
{"enabled":true,"seat":2,"multiplier":2,"method":"dice","dice":[3,4],"apply_honba":false,"apply_nagashi":false,"apply_noten":false,"big":false}
~~~

`method` は dice、random、fixed のいずれか。サイコロ以外の `dice` は null。`big` は大割れ目モードを示す。無効時は enabled=false、seat=null、multiplier=1、dice=null。抽選用のシードや牌山は送らない。

有効時のみ `round_end` に `wareme`、席順の追加収支 `wareme_delta`、和了・流し満貫の精算ごとの `breakdown` を付ける。各要素は受取席 `winner`、本場を除く通常支払額 `normal`、支払倍率 `factors`、実際の本場分 `honba`（以上3配列は席順）、本場・供託を除く倍率適用後の合計 `received`。既存の `payments` は倍率適用後の本場込み実支払額。供託は別途 `riichi_sticks` で示す。

### 型と公開範囲

配列の順序を維持する。以下の ? は null を許す意味で、実際のキーには付けない。未使用の候補フィールドも null で出力し、tsumogiri は既定 false。

|オブジェクト|キーと型|
|---|---|
|Tile|id 整数、code 文字列|
|Discard|code 文字列、tsumogiri・riichi・called 真偽値|
|TableMeld|action 文字列、tiles 文字列配列、from_seat・discard_index 整数?|
|players の各要素|seat・score・concealed_count・riichi_level 整数、riichi・riichi_pending・ippatsu 真偽値、river は Discard 配列、melds は TableMeld 配列|
|self|seat 整数、hand は Tile 配列、drawn_tile は Tile?、furiten は discard・temporary・riichi・active の真偽値を持つオブジェクト|
|legal_actions の各要素|id 整数、action 文字列、tile_id・meld_index・discard_index 整数?、tsumogiri 真偽値、tile_ids 整数配列?、forbidden 文字列配列?|
|match_end.results の各要素|rank は1始まりの整数、seat・score は整数、points は小数を含む数値|

|state内の項目|内容|
|---|---|
|round|wind は east／south／west、number は1～4、dealer_seat は0～3。honba と riichi_sticks は本数|
|turn_seat|ツモ・打牌・槓の主体。反応時は要求の宛先とは異なる|
|players|席ID順4件。concealed_count は手牌枚数、要求時の自席は別枠のツモも含む|
|self|hand はツモを含めない。drawn_tile は別の Tile または null。furiten.active は3フラグの論理和|
|wall|live_tiles_remaining と rinshan_draws_remaining は非負整数|
|dora|indicators が表示牌、tiles が対応するドラ。どちらも牌コード配列|
|target / pending_kan|対象牌コードと槓の種類。該当しない場合は null|
|unseen_tile_counts|通常34種をキーに0～4。自分の牌・公開牌を4から引く。他家手牌と王牌の未知分も含む|

|event_type|payload のキーと型|
|---|---|
|draw|seat 整数、tile は本人のみ Tile、他席 null、rinshan 真偽|
|discard|seat 整数、discard は Discard|
|riichi|seat・level・pot は整数、scores は席順の整数4個|
|kan_declared|seat、action、tile は牌コード文字列、meld_index は加槓時の整数または null|
|meld|seat、meld_index、meld は公開用 TableMeld|
|dora|indicator と tile は牌コード、live_tiles_remaining は整数|
|penalty|seat と移動後の scores|

### 席0で採取した通信

既存の付属AIによる実例。冒頭の match_start は上の既定値の例と同じ。以下は続く3行。

~~~jsonl
{"type":"round_start","state":{"round":{"wind":"east","number":1,"dealer_seat":0,"honba":0,"riichi_sticks":0},"turn_seat":0,"players":[{"seat":0,"score":25000,"riichi":false,"concealed_count":13,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false},{"seat":1,"score":25000,"riichi":false,"concealed_count":13,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false},{"seat":2,"score":25000,"riichi":false,"concealed_count":13,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false},{"seat":3,"score":25000,"riichi":false,"concealed_count":13,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false}],"self":{"seat":0,"hand":[{"id":0,"code":"5s"},{"id":1,"code":"7m"},{"id":2,"code":"8m"},{"id":3,"code":"1s"},{"id":4,"code":"2s"},{"id":5,"code":"8p"},{"id":6,"code":"2z"},{"id":7,"code":"3m"},{"id":8,"code":"4p"},{"id":9,"code":"3z"},{"id":10,"code":"1z"},{"id":11,"code":"4p"},{"id":12,"code":"9p"}],"drawn_tile":null,"furiten":{"discard":false,"temporary":false,"riichi":false,"active":false}},"wall":{"live_tiles_remaining":70,"rinshan_draws_remaining":4},"dora":{"indicators":["1m"],"tiles":["2m"]},"unseen_tile_counts":{"1m":3,"2m":4,"3m":3,"4m":4,"5m":4,"6m":4,"7m":3,"8m":3,"9m":4,"1p":4,"2p":4,"3p":4,"4p":2,"5p":4,"6p":4,"7p":4,"8p":3,"9p":3,"1s":3,"2s":3,"3s":4,"4s":4,"5s":3,"6s":4,"7s":4,"8s":4,"9s":4,"1z":3,"2z":3,"3z":3,"4z":4,"5z":4,"6z":4,"7z":4},"target":null,"pending_kan":null,"rinshan":false,"wareme":{"enabled":false,"seat":null,"multiplier":1,"method":"dice","dice":null,"apply_honba":false,"apply_nagashi":false,"apply_noten":false,"big":false}}}
{"type":"event","event_id":1,"event_type":"draw","payload":{"seat":0,"tile":{"id":52,"code":"8p"},"rinshan":false}}
{"request_id":1,"phase":"draw","state":{"round":{"wind":"east","number":1,"dealer_seat":0,"honba":0,"riichi_sticks":0},"turn_seat":0,"players":[{"seat":0,"score":25000,"riichi":false,"concealed_count":14,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false},{"seat":1,"score":25000,"riichi":false,"concealed_count":13,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false},{"seat":2,"score":25000,"riichi":false,"concealed_count":13,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false},{"seat":3,"score":25000,"riichi":false,"concealed_count":13,"river":[],"melds":[],"riichi_level":0,"riichi_pending":false,"ippatsu":false}],"self":{"seat":0,"hand":[{"id":0,"code":"5s"},{"id":1,"code":"7m"},{"id":2,"code":"8m"},{"id":3,"code":"1s"},{"id":4,"code":"2s"},{"id":5,"code":"8p"},{"id":6,"code":"2z"},{"id":7,"code":"3m"},{"id":8,"code":"4p"},{"id":9,"code":"3z"},{"id":10,"code":"1z"},{"id":11,"code":"4p"},{"id":12,"code":"9p"}],"drawn_tile":{"id":52,"code":"8p"},"furiten":{"discard":false,"temporary":false,"riichi":false,"active":false}},"wall":{"live_tiles_remaining":69,"rinshan_draws_remaining":4},"dora":{"indicators":["1m"],"tiles":["2m"]},"unseen_tile_counts":{"1m":3,"2m":4,"3m":3,"4m":4,"5m":4,"6m":4,"7m":3,"8m":3,"9m":4,"1p":4,"2p":4,"3p":4,"4p":2,"5p":4,"6p":4,"7p":4,"8p":2,"9p":3,"1s":3,"2s":3,"3s":4,"4s":4,"5s":3,"6s":4,"7s":4,"8s":4,"9s":4,"1z":3,"2z":3,"3z":3,"4z":4,"5z":4,"6z":4,"7z":4},"target":null,"pending_kan":null,"rinshan":false,"wareme":{"enabled":false,"seat":null,"multiplier":1,"method":"dice","dice":null,"apply_honba":false,"apply_nagashi":false,"apply_noten":false,"big":false}},"legal_actions":[{"id":1,"action":"discard","tile_id":0,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":2,"action":"discard","tile_id":1,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":3,"action":"discard","tile_id":2,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":4,"action":"discard","tile_id":3,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":5,"action":"discard","tile_id":4,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":6,"action":"discard","tile_id":5,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":7,"action":"discard","tile_id":6,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":8,"action":"discard","tile_id":7,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":9,"action":"discard","tile_id":8,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":10,"action":"discard","tile_id":9,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":11,"action":"discard","tile_id":10,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":12,"action":"discard","tile_id":11,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":13,"action":"discard","tile_id":12,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},{"id":14,"action":"discard","tile_id":52,"tsumogiri":true,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null}],"type":"action_request"}
~~~

既存AIが選んだ応答例。サンプルAIは別の合法手を選ぶことがある。

~~~json
{"type":"action_response","request_id":1,"action_id":7}
~~~

以降は同じ半荘から順に抜粋した通知。中間の行は省略している。

~~~jsonl
{"type":"event","event_id":2,"event_type":"discard","payload":{"seat":0,"discard":{"code":"2z","tsumogiri":false,"riichi":false,"called":false}}}
{"type":"event","event_id":3,"event_type":"draw","payload":{"seat":1,"tile":null,"rinshan":false}}
{"type":"event","event_id":49,"event_type":"riichi","payload":{"seat":3,"level":1,"scores":[25000,25000,25000,24000],"pot":1}}
{"type":"round_end","reason":"ron","details":[{"winner":3,"han":1,"fu":50,"yakuman":0,"yaku":[{"name":"立直","han":1,"yakuman":false,"responsible":null}],"wait":"Ryanmen","payments":[1600,0,0,0],"riichi_sticks":3,"last":"4p","hand":[{"id":0,"code":"1s"},{"id":1,"code":"1s"},{"id":2,"code":"2p"},{"id":4,"code":"4s"},{"id":5,"code":"8s"},{"id":6,"code":"9s"},{"id":7,"code":"4s"},{"id":8,"code":"6s"},{"id":10,"code":"3p"},{"id":12,"code":"9s"},{"id":59,"code":"9s"},{"id":67,"code":"7s"},{"id":75,"code":"1s"}],"melds":[],"ura":"7p","ura_indicators":["7p"]}],"scores":[22400,24000,25000,28600],"tenpai":[],"revealed":[],"nagashi":[],"dealer_repeats":false,"delta":[-2600,-1000,0,3600],"pot":0}
{"type":"round_end","reason":"tsumo","details":[{"winner":1,"han":4,"fu":30,"yakuman":0,"yaku":[{"name":"立直","han":1,"yakuman":false,"responsible":null},{"name":"門前清自摸和","han":1,"yakuman":false,"responsible":null},{"name":"断么九","han":1,"yakuman":false,"responsible":null},{"name":"赤ドラ","han":1,"yakuman":false,"responsible":null}],"wait":"Kanchan","payments":[4000,0,4000,4000],"riichi_sticks":2,"last":"7p","hand":[{"id":3,"code":"5s"},{"id":6,"code":"6p"},{"id":8,"code":"3m"},{"id":9,"code":"3m"},{"id":10,"code":"4m"},{"id":11,"code":"6m"},{"id":12,"code":"6p"},{"id":52,"code":"8p"},{"id":60,"code":"4s"},{"id":68,"code":"3s"},{"id":72,"code":"5p"},{"id":80,"code":"0m"},{"id":84,"code":"4p"}],"melds":[],"ura":"8m","ura_indicators":["8m"]}],"scores":[17400,37000,21000,24600],"tenpai":[],"revealed":[],"nagashi":[],"dealer_repeats":true,"delta":[-5000,13000,-4000,-4000],"pot":0}
{"type":"event","event_id":205,"event_type":"meld","payload":{"seat":3,"meld_index":0,"meld":{"action":"pon","tiles":["5m","5m","5m"],"from_seat":2,"discard_index":6}}}
{"type":"event","event_id":237,"event_type":"dora","payload":{"indicator":"4m","tile":"5m","live_tiles_remaining":64}}
{"type":"round_end","reason":"exhaustive","details":[],"scores":[13500,16700,29200,39600],"tenpai":[0,1,2],"revealed":[{"seat":0,"tiles":["8m","6s","7s","8m","0s","5p","7p"]},{"seat":1,"tiles":["8p","2s","9m","3s","1p","9m","6p","2p","1s","9p","7p","4p","3p"]},{"seat":2,"tiles":["4p","7p","0p","4m","4p","4p","9p","0m","6m","5p"]}],"nagashi":[],"dealer_repeats":true,"delta":[1000,0,1000,-3000],"pot":1}
{"type":"match_end","status":"completed","results":[{"rank":1,"seat":3,"score":46900,"points":66.9},{"rank":2,"seat":2,"score":28500,"points":8.5},{"rank":3,"seat":1,"score":13800,"points":-26.2},{"rank":4,"seat":0,"score":10800,"points":-49.2}]}
~~~

## 5. 対局ルール

既定はアプリの「Mリーグ仕様」。配牌は各13枚で、親のツモから開始する。打牌後はロンを優先し、次にポン・大明槓、最後にチーを判定する。親の和了・聴牌流局で連荘し、流局か親和了で本場を増やす。1本場につきロン300点、ツモ各100点。立直料は1000点。局精算後の点棒合計と供託本数×1000の合計は常に100000点とする。

以下は設定JSONを読み書きするための値一覧と裁定。個別設定を優先し、従来ルール固有の設定を初期値と混同しない。

### 基本設定

初期設定画面で次の基本5項目、細則と得点計算・ローカル役・特殊ルールを選択する。設定ファイルの `rules` で省略した項目には初期値を使う。

| 項目 | 設定キー | 初期値 | 初期値から変更したとき |
| --- | --- | --- | --- |
| 赤五 | red_fives | オン | 3枚とも通常の五に置き換える |
| 喰いタン | open_tanyao | オン | 断么九を門前に限定する。副露してほかに役がなければロン・ツモを提示しない |
| 一発 | ippatsu | オン | 立直後も一発を加算しない |
| 流し満貫 | nagashi_mangan | オフ | 成立時に満貫ツモ相当を精算する |
| 切り上げ満貫 | kiriage_mangan | オン | 4翻30符・3翻60符は基本点1,920点で計算する |

#### 特殊ルール（riichi-options-v6）

割れ目を実装。設定は `rules.wareme` に保存する。

| キー | 初期値 | 設定値 |
| --- | --- | --- |
| mode | 0 | 0＝なし、1＝割れ目（2倍）、2＝大割れ目（2倍または4倍）、3＝常時4倍 |
| method | 0 | 0＝サイコロ、1＝完全ランダム、2＝プレイヤー指定 |
| seat | 0 | 固定するプレイヤーの席ID（0～3）。画面のプレイヤー1～4に対応 |
| keep | false | true なら親が変わるまで対象・倍率・出目を維持。固定時は倍率のみ再抽選の対象 |
| apply_honba / apply_nagashi / apply_noten | 各false | 本場・流し満貫・不聴罰符への個別適用。流し満貫は基本設定もオンのときだけ有効 |

サイコロ2個の合計を親からツモ順に数える（親を1）。完全ランダムでは4席を均等に選ぶ。大割れ目はゾロ目、サイコロ以外では別抽選で1/6の確率で4倍になる。プレイヤー指定はシリーズ中の席IDを固定し、席風の移動には追随しない。

責任払い・複数ロンの本場配分を先に確定し、支払者・受取者のいずれかが対象の支払いだけを1回倍付けする。立直料、供託、罰点、トビ賞、順位点は通常額。トビ判定は倍率適用後の点数を使う。不聴罰符は割れ目席の通常の受払額に倍率を適用し、追加額を相手側で100点単位に均分する。2人聴牌・2人不聴で余る100点は割れ目席からツモ順に近い相手に配分する（2倍時は800点と700点、4倍時は2,300点と2,200点）。

#### ローカル役（riichi-options-v5以降）

人和・大車輪系に対応する。以下は `rules.local` のキー。未指定の場合は初期値を使う。

| キー | 初期値 | 設定値 |
| --- | --- | --- |
| renhou | 0 | 0＝なし、1＝5翻役、2＝満貫、3＝倍満、4＝役満 |
| renhou_stack | false | 人和を役満にしたとき、他の役満と複合するか |
| daisharin / daisuurin / daichikurin | 各false | 筒子・萬子・索子の順に個別に有効化 |
| range | 0 | 0＝2～8限定、1＝連続する7種類、2＝同一色の七対子 |
| value | 1 | 0＝倍満、1＝役満、2＝ダブル役満 |
| wheel_stack | true | 大車輪系を役満・ダブル役満にしたとき、他の役満と複合するか |

子の第一ツモ前で鳴き・槓のない間は、人和だけでもロンできる。ダブル立直の宣言・成立では機会を失わない。槍槓・フリテンは対象外。見逃しには同巡フリテンを適用する。5翻役では他役・ドラと合算して数え役満設定を適用する。

大車輪系は門前の同一色7種類各2枚が必要。赤五を通常の五と同種に数え、暗槓を含めて槓は不可。満貫・倍満の保証額は通常の最高得点と比較し、同点時は通常の内訳とローカル役の成立を併記する。役満扱いでは通常役・数え役満を加えない。人和と大車輪系の役満を合算するには両方の複合許可が必要。複合不可なら高い方を採用する。4役自体には責任払いなし。

#### 得点計算（riichi-options-v4以降）

| rules 内のキー | 初期値 | 設定値 |
| --- | --- | --- |
| counted_yakuman | 0 | 0＝なし（三倍満上限）、1＝役満上限、2＝ダブル役満上限、3＝13翻ごとに1倍加算 |
| double_wind_pair_fu | 2 | 2または4。場風と自風の両方に該当する雀頭の符数 |

数え役満は13翻から。役のある通常手に赤・表・裏・槓・槓裏ドラを含めた合計翻数を使う。設定2では26翻以上が一律ダブル役満。設定3では39翻で3倍、52翻で4倍となる。純粋な役満と複合せず、責任払いも発生しない。複数ロンは各手を個別に計算する。

連風牌の雀頭は門前・副露の両方に適用し、単騎待ちの2符を別に加える。どちらも平和は成立せず、七対子は25符、連風牌の刻子と槓子は2翻のまま。各和了形の符を計算して切り上げ満貫を反映し、最高得点の形を選ぶ。

旧設定との互換のため、`m_league: false` でキーを省略した場合は、数え役満1倍上限・連風牌の雀頭4符を各項目の既定値にする。明示した値は基本裁定にかかわらず優先する。

#### 複数ロン・トビ・途中流局の設定

GUIで保存する場合も、JSONで直接指定する場合も同じ値を使う。下表の列挙値は左から順に整数0、1、2、3。真偽値の初期値はすべて false。

| rules 内のキー | 内容 |
| --- | --- |
| ron.mode | 頭ハネ、ダブロン・三家和流局、トリプルロン可 |
| ron.honba | 上家取り、均等、全員（初期値2） |
| ron.share_sticks / first_dealer / triple_rotate | 供託均等、最優先の親のみ連荘、三家和時に親流れ |
| ron.triple_honba | 追加、維持、リセット |
| bust.limit / minimum | なし・0点未満・0点以下 ／ 制限なし・1000点以上・1000点超。トビ有効時は minimum に1か2を指定 |
| bust.immediate / award | 立直成立時も判定 ／ トビ賞ポイント（0でなし、任意指定は0.1～999.9） |
| bust.ron_split / nagashi_split | それぞれ上家取り、均等、全員、なし |
| draws.nine / threshold | なし・任意・強制 ／ 必要種類数は9（初期値）・10・11のいずれか |
| draws.first / four_riichi | なし・風牌・字牌・全牌種 ／ 四家立直で流局するか |
| draws.kans / timing | なし・複数人・必ず ／ 槓成立直後・嶺上ツモ後・打牌後 |
| draws.terminals / discards / riichi / kan | 九種九牌・第一打一致・四家立直・四槓散了の各オブジェクトに dealer（連荘、親流れ、聴牌時のみ連荘）と honba（追加、維持、リセット）を指定 |

#### Mリーグ仕様（初期値）

`rules.m_league` が true の場合の初期値を示す。個別設定を優先する。

- 1局の和了は1人。複数ロンは放銃者の下家、対面、上家の順で頭ハネする。途中流局はすべて無効。4槓目でも嶺上ツモへ進み、5槓目は禁止する。
- 持ち点が負でも続行し、立直料も支払える。門前聴牌で通常山に1枚以上残っていれば立直可能。暗槓の槍槓は国士無双を含めて不可。
- 連風牌の雀頭は2符。通常手は三倍満を上限とし、役満の複合を認める。大三元・大四喜に加え、4つ目の槓を大明槓させた場合の四槓子も責任払いの対象。責任者が本場分を負担する。
- 25,000点開始。南4局は親和了・親聴牌流局で連荘し、親が流れた時点で終了する。西入なし。荒牌時の聴牌はアプリが自動判定する。
- 成績は（持ち点−30,000）÷1,000に順位点（＋50、＋10、−10、−30）を加える。同点は同順位で該当順位点を均分し、0.1ポイントの端数を起家順で配る。残供託は首位に配分し、3人同点なら1本につき起家順に400・300・300点とする。

#### 従来の裁定（旧版の牌譜と `m_league: false`）

以下は従来の初期値。個別の設定を優先する。従来設定で ron、bust、draws が省略された場合は対応する従来の裁定を補う。

136枚、各色赤五1。喰いタン、後付け、一発、裏・槓・槓裏あり。ドラ以外の役が必要。最高得点の分解と待ちを採用。
通常役は立直、両立直、一発、門前清自摸和、平和、断么九、一盃口、二盃口、役牌、海底、河底、嶺上、槍槓、七対子、対々和、三暗刻、三槓子、三色同順・同刻、一気通貫、混全帯么九、純全帯么九、混老頭、小三元、混一色、清一色。
役満は天和、地和、国士無双、四暗刻、大三元、小四喜、大四喜、字一色、緑一色、清老頭、九蓮宝燈、四槓子。複合あり。純正九蓮、国士十三面、四暗刻単騎、大四喜も各1倍。大三元・大四喜の責任払いは対象分をツモ全額、ロン放銃者と折半。
七対子25符、平和ツモ20符、喰い平和形ロン30符。他は10符切上げ。切上げ満貫なし。13翻以上は数え役満1倍。
採点時は連風牌の雀頭を4符とする。同点の和了形は役満倍率、翻、符の順で高いものを選ぶ。責任払いの本場はロンで放銃者、全額責任払いのツモで責任者、他の役満分も含む複合ツモで各家が通常どおり負担する。
門前聴牌、1000点以上、山4枚以上で立直可。宣言牌ロンなら不成立。成立後は和了、ツモ切り、ツモ牌を含み待ち・面子構成不変の暗槓のみ。
自河に待ちがあれば全待ちロン不可。合法ロン見送りは次の自摸まで、立直後は局終了までロン不可。自摸可。

- フリテン判定では赤五と通常五を同種とし、鳴かれた自分の捨牌も含める。手変わりのたびに現在の全待ちを自河と照合する。フリテン立直は可能。
- ロン可能な場面で別の行動を選ぶと見逃しになる。槍槓も対象。役なしなどでロンできない牌は見逃しに含めない。同巡内のチー・ポンや他家の鳴きでは解除せず、立直前の見逃しは次の自分のツモ（嶺上を含む）で解除する。
- 立直宣言時点では点棒を移動しない。宣言牌のロン判定後に立直料を供託し、鳴きのない自分の第一打なら両立直とする。一発は次の自分のツモまで（そのツモを含む）。立直後の見逃しは自分の次のツモでも解除しない。

ロン優先、ダブロン可、三家和流局。ポン・大明槓優先、チーは下家のみ。同順位は打牌席から次ツモ順。加槓は槍槓、暗槓は国士のみ槍槓可。確認後に成立、四槓散了を除き全槓即ドラ公開、嶺上ツモ。
チー・ポンの直後は現物と筋の食い替えを禁止する。例として三筒を四五筒でチーした直後は三筒・六筒を切れない。赤五と通常五は同種。打牌可能な牌が残らない鳴きは候補から除く。
鳴きまたは暗槓の成立で全員の一発と初巡の特例が消える。立直宣言牌を鳴かれた場合は立直成立後に一発が消える。暗槓だけなら門前を維持する。立直後の暗槓はツモ牌を含み、待ちが同一で全和了分解で対象の暗刻が確定する場合だけ認める。
通常山が空ならロンだけを受け付け、槓は合計4回まで。複数人が計4回槓を成立させると、4回目の槓ドラ公開・嶺上ツモの前に四槓散了。同一人物の4槓は続行する。
荒牌は聴牌・不聴間3000点。流し満貫は各成立者に満貫ツモ相当。途中流局は九種九牌、四風連打、四家立直、三家和、四槓散了。

- 九種九牌は誰の鳴き・暗槓もない自分の最初のツモ時、ツモ牌を含む14枚に幺九牌が9種類以上あれば任意で宣言できる。そのまま続行や和了も選べる。
- 四風連打は鳴き・暗槓がなく、全員の第一打が同一の風牌で、ロンがないときに成立する。三元牌は対象外。
- 四家立直は4人目の立直成立後に判定し、供託を持ち越す。宣言牌へのロンと三家和を優先し、その場合は宣言者から立直料を取らない。すべての途中流局は不聴罰符なしで連荘し、本場を増やす。
- 荒牌時に自河が1枚以上で、すべて幺九牌かつ1枚も鳴かれていなければ流し満貫。自分からの鳴きは可。成立者ごとに親なら各4000点、子なら親4000点・他の子各2000点を受け取る。複数成立では成立者間の支払いも合算する。本場の上乗せ、不聴罰符の精算、供託の受け取りは行わない。流局として本場を増やし、親の聴牌で連荘を判定する。

親和了・親聴牌流局・途中流局で連荘。流局・親和了は本場加算、子のみ和了でリセット。1本場ロン300、自摸各100。ダブロンは各人に本場、供託は放銃者から近い和了者。残供託は終局時首位へ。
25000点開始。障害精算後0未満で終了。南4親流れで首位30000以上なら終局、未達なら西入。南4以降親和了・聴牌流局で親が30000以上首位なら終了。西入後は精算後首位30000以上または西4精算で終了。同点は初期席順。成績=(点棒−30000)/1000+順位ウマ(20,10,-10,-20)+首位オカ20。小数保持。

## 6. 牌譜の保存と再生

1半荘1ファイル、UTF-8のJSON Lines。ホスト専用で、他家の手牌と山を含む。再生時はファイル内のモジュールや引数を実行せず、記録された配牌・ツモ・決定・精算から復元する。通し再生、1手ずつの移動、局別の要約を用意する。中断記録は理由を表示し、破損・欠落はエラーとして扱う。

既存版の wall_version は net10-shuffle-v1。別の山生成方式を使う場合は実際の方式を識別できる値にする。旧ホストがシードから山を再計算する場合、方式や候補順が異なる牌譜の検証には失敗することがある。

人間席は `header.settings.players` のモジュール未設定席。設定ファイルで席の項目を省略した場合も、牌譜にはその席を `module: null` として補う。人間が選択した合法手は通常の `decision`（`substitute: false`）に記録する。誤入力・待ち時間・GUIでの確定前の選択は記録しない。CLIでのQや入力終了、GUIでの中断操作は `fault` を伴わない `match_end`（`aborted`）として記録する。GUIで保存した牌譜もCLIの単独再生に対応し、再生中に行動の再入力は不要。

decision.phase は判断時点、choice は応答した候補。競合した鳴きは event_type が meld の確定通知に従う。kan_declared だけでは槓を確定しない。draw.rinshan が true のとき嶺上ツモ。

宣言牌の discard と立直成立の riichi を区別する。九種九牌の decision の直後には round_end が続く。流局理由、聴牌者、公開手牌、流し満貫の支払い、連荘条件は 第4章 の局結果を参照。旧版にはこれらの追加項目が含まれない。

障害の fault は seat、code、reason、round、honba、phase、request_id を記録する。起動失敗は phase が startup、通知時の障害は notification で、いずれも request_id は null。行動要求時は decision.requestId と対応する。test では fault の直後に match_end（aborted）を記録する。match では以降の該当席の decision.substitute が true になる。罰点は最初の配牌前または局精算後に、障害席ごとに1回だけ event_type が penalty のイベントとして記録する。局内の round_end.delta に罰点は含まれない。

山の添字は0始まり。配牌0〜51、通常ツモ52〜121（槓成立ごとに末尾を1枚短縮）、表表示牌130・128・126・124・122、裏表示牌は各表の次、嶺上牌132〜135。公開・取得は記載順。槓成立直後に四槓散了とする設定では4回目の追加表示と嶺上ツモを行わない。

### ホスト専用のJSON Lines抜粋

header と round_start は通信と異なる。draw は event で包まず drawn を保存し、decision だけ要求番号は requestId。fault は request_id。公開イベントは event のまま保存。末尾の round_end と match_end は第4章と同形。次は最初の数行で、テスト用の記録スクリプト名だけを通常の起動名に置換した。再生には末尾まで必要。

~~~jsonl
{"type":"header","settings":{"mode":"test","response_timeout_ms":5000,"players":[{"seat":0,"module":"Mahjong.BasicAI.JS/player.js","arguments":null},{"seat":1,"module":"Mahjong.BasicAI.JS/player.js","arguments":null},{"seat":2,"module":"Mahjong.BasicAI.JS/player.js","arguments":null},{"seat":3,"module":"Mahjong.BasicAI.JS/player.js","arguments":null}],"rules":{"m_league":true,"red_fives":true,"open_tanyao":true,"ippatsu":true,"nagashi_mangan":false,"kiriage_mangan":true,"counted_yakuman":0,"double_wind_pair_fu":2,"wareme":{"mode":0,"method":0,"seat":0,"keep":false,"apply_honba":false,"apply_nagashi":false,"apply_noten":false},"local":{"renhou":0,"renhou_stack":false,"daisharin":false,"daisuurin":false,"daichikurin":false,"range":0,"value":1,"wheel_stack":true},"ron":{"mode":0,"honba":2,"share_sticks":false,"first_dealer":false,"triple_rotate":false,"triple_honba":0},"bust":{"limit":0,"minimum":0,"immediate":false,"award":0,"ron_split":0,"nagashi_split":0},"draws":{"nine":0,"threshold":9,"first":0,"four_riichi":false,"kans":0,"timing":0,"terminals":{"dealer":0,"honba":0},"discards":{"dealer":0,"honba":0},"riichi":{"dealer":0,"honba":0},"kan":{"dealer":0,"honba":0}}},"play_speed":"standard","series_length":1,"replay_directory":"Replays","round_result_seconds":0,"final_result_seconds":0},"seed":42,"wall_version":"net10-shuffle-v1","protocol_version":1,"ruleset":"riichi-options-v6"}
{"type":"round_start","round":0,"honba":0,"pot":0,"wall":["5s","6m","5m","1s","7m","1p","8s","1s","8m","9s","2m","2p","1s","0p","7p","3p","2s","6m","2z","4s","8p","1p","9m","8s","2z","4s","3m","9s","3m","5z","8s","4s","4p","1p","8p","6s","3z","9m","1m","3z","1z","2s","6p","3p","4p","3z","6m","6p","9p","8m","4m","9s","8p","2p","2m","7s","4m","5m","2z","9s","2s","7p","5s","3s","9p","7m","9p","7s","4m","4z","7s","7m","5p","2m","8m","1s","5p","3s","9m","2p","6z","7z","6m","4m","4p","4s","9p","9m","1z","5z","1m","1z","3m","3s","1p","4p","5p","2s","7z","2p","6s","7p","6s","3m","3p","6z","1z","8s","5m","5z","4z","7z","6z","6z","3s","4z","5z","8p","0s","3z","2m","1m","3p","4z","7m","6p","6p","8m","7s","6s","1m","7p","5s","7z","0m","2z"],"hands":[[{"id":0,"code":"5s"},{"id":1,"code":"7m"},{"id":2,"code":"8m"},{"id":3,"code":"1s"},{"id":4,"code":"2s"},{"id":5,"code":"8p"},{"id":6,"code":"2z"},{"id":7,"code":"3m"},{"id":8,"code":"4p"},{"id":9,"code":"3z"},{"id":10,"code":"1z"},{"id":11,"code":"4p"},{"id":12,"code":"9p"}],[{"id":0,"code":"6m"},{"id":1,"code":"1p"},{"id":2,"code":"9s"},{"id":3,"code":"0p"},{"id":4,"code":"6m"},{"id":5,"code":"1p"},{"id":6,"code":"4s"},{"id":7,"code":"5z"},{"id":8,"code":"1p"},{"id":9,"code":"9m"},{"id":10,"code":"2s"},{"id":11,"code":"3z"},{"id":12,"code":"8m"}],[{"id":0,"code":"5m"},{"id":1,"code":"8s"},{"id":2,"code":"2m"},{"id":3,"code":"7p"},{"id":4,"code":"2z"},{"id":5,"code":"9m"},{"id":6,"code":"3m"},{"id":7,"code":"8s"},{"id":8,"code":"8p"},{"id":9,"code":"1m"},{"id":10,"code":"6p"},{"id":11,"code":"6m"},{"id":12,"code":"4m"}],[{"id":0,"code":"1s"},{"id":1,"code":"1s"},{"id":2,"code":"2p"},{"id":3,"code":"3p"},{"id":4,"code":"4s"},{"id":5,"code":"8s"},{"id":6,"code":"9s"},{"id":7,"code":"4s"},{"id":8,"code":"6s"},{"id":9,"code":"3z"},{"id":10,"code":"3p"},{"id":11,"code":"6p"},{"id":12,"code":"9s"}]],"scores":[25000,25000,25000,25000]}
{"type":"draw","seat":0,"drawn":{"id":52,"code":"8p"},"rinshan":false}
{"type":"decision","seat":0,"requestId":1,"phase":"draw","choice":{"id":7,"action":"discard","tile_id":6,"tsumogiri":false,"tile_ids":null,"meld_index":null,"discard_index":null,"forbidden":null},"substitute":false}
{"type":"event","event_id":2,"event_type":"discard","payload":{"seat":0,"discard":{"code":"2z","tsumogiri":false,"riichi":false,"called":false}}}
~~~

## 7. 互換性の確認

1. 第3章のプレイヤーを保存し、Python 3を指定する。第4章の通信例のうち round_start、event、action_request の3行を順に入力する。下記の1行だけが返り、終了通知または入力終了で停止することを確認する。

~~~json
{"type": "action_response", "request_id": 1, "action_id": 14}
~~~

2. 同じファイルを4席に登録して半荘を完走する。要求番号の飛びを許容し、毎回の action_id がその要求の候補に含まれることを確認する。新しい戦略なら上の例と別の合法手でもよい。
3. 1席を人間にして他家の手牌が隠れること、2席を空けると開始できないことを確認する。観戦中もAIへの通信に山、シード、他家の非公開牌を含めない。
4. 不正なIDや時間切れを試し、test は中断、match は罰点1回と代行になることを確認する。牌譜を再生し、点数移動、最終順位、中断理由を照合する。
5. 既存アプリが使える場合は新しいプレイヤーを接続する。新しいアプリには既存プレイヤーを接続し、双方で登録から終局まで確認する。
6. ネットワークを切断した状態で起動、接続テスト、半荘の完走、結果保存、牌譜再生を確認する。通信ログなどで、ホストと各モジュールが外部サーバーへの接続を試みていないこと、モジュールがネットワーク上のファイルやサービスを参照していないことも確認する。
