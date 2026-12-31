# JSON Lines v1

初めてAIを作る場合は[AI開発者マニュアル](AI-Guide.md)と[ブラウザーで試せる8局面](AI-Guide.html#lab)を参照。

UTF-8、1行1オブジェクト、ログはstderr。ホストから match_start(protocol_version,seat,ruleset,rules,scores)、各局 round_start(state)、event(event_id,event_type,payload)、action_request(request_id,phase,state,legal_actions)、round_end(理由、和了者、役翻符、公開牌、移動、点数)、最後に match_end(status、順位・成績または中断理由)。要求だけに {"type":"action_response","request_id":42,"action_id":1} と応答。複数席の反応は同時点の状態で収集後に裁定。

### 外部モジュールの起動

ホスト設定の `players[].module` に実行ファイルまたはスクリプトのパスを指定する。`.py` は Python 3（`-u`、標準入出力をUTF-8に設定）、`.js`・`.mjs`・`.cjs` は Node.js で起動する。任意の `players[].runtime` には実行環境のEXEのパスを指定できる。省略時は自動検出する。`arguments` はスクリプトのパスの後ろに配列の順で渡す。相対パスの基準はホストの作業ディレクトリ。EXEの従来の引数形式も使える。起動情報はホスト側の設定と牌譜ヘッダーに保存し、他席には送信しない。

### 対局前の接続テスト

GUIからテストする場合も同じ通信形式を使う。対象の席を親にした独立した模擬局で、match_start、round_start、event、action_request を通常どおり送る。他席の選択はホストが代行する。2回の合法な応答を確認すると、match_end（status は aborted、reason は「接続テスト完了」）で終了する。各席に送る情報は対局時と同じ範囲に限る。テストの中止・障害時は終了通知が届かないことがある。

### 対局ルール

Android版の東風戦では `match_start.rules.east_only` が true になる。省略時は東南戦であり、従来の通信形式を維持する。

`match_start` で全席に `ruleset` と `rules` を送信する。各キーの意味は[対局ルール](Rules.md)を参照。一発オフでは `players[].ippatsu` は常に false。`riichi-options-v6` では `ron`、`bust`、`draws` に加えて `counted_yakuman`（0～3）と `double_wind_pair_fu`（2または4）、`local`（人和・大車輪系）、`wareme`（割れ目設定）を全席へ通知する。

```json
{"type":"match_start","protocol_version":1,"seat":0,"ruleset":"riichi-options-v6","rules":{"m_league":true,"red_fives":true,"open_tanyao":true,"ippatsu":true,"nagashi_mangan":false,"kiriage_mangan":true,"counted_yakuman":0,"double_wind_pair_fu":2,"wareme":{"mode":0,"method":0,"seat":0,"keep":false,"apply_honba":false,"apply_nagashi":false,"apply_noten":false},"local":{"renhou":0,"renhou_stack":false,"daisharin":false,"daisuurin":false,"daichikurin":false,"range":0,"value":1,"wheel_stack":true},"ron":{"mode":0,"honba":2,"share_sticks":false,"first_dealer":false,"triple_rotate":false,"triple_honba":0},"bust":{"limit":0,"minimum":0,"immediate":false,"award":0,"ron_split":0,"nagashi_split":0},"draws":{"nine":0,"threshold":9,"first":0,"four_riichi":false,"kans":0,"timing":0,"terminals":{"dealer":0,"honba":0},"discards":{"dealer":0,"honba":0},"riichi":{"dealer":0,"honba":0},"kan":{"dealer":0,"honba":0}}},"scores":[25000,25000,25000,25000]}
```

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

## フリテン・立直（共通）

state.self.furiten は自席にだけ送る。discard は自河に現在の待ちがある状態、temporary は立直前の一時的な見逃し、riichi は立直後の見逃し。いずれかが true なら active が true となり、ロン・槍槓は候補に入らない。ツモ時の discard はツモ牌を手牌に加える前の待ちで判定する。チー・ポン後は打牌が確定してから待ちを再計算する。

players[] の riichi_pending は宣言牌への応答待ち、riichi は成立済みを示す。riichi_level は0（未成立）、1（立直）、2（両立直）。ippatsu は一発の有効期間を示す。discard.riichi は宣言牌の印で、成立の判定には後続の riichi イベント（seat、level、scores、pot）を使う。

## 副露・槓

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

```json
{"id":1,"action":"chi","tile_id":null,"tsumogiri":false,"tile_ids":[2,9],"meld_index":null,"discard_index":5,"forbidden":["3p","6p"]}
```

players[].melds は成立順の配列。各要素は action、tiles、from_seat、discard_index を含む。取得元の river[].called は true。暗槓は取得元2項目が null で、他家には赤を通常の五にまとめて牌種だけを公開する。ポンの加槓は元の位置と取得元を維持する。未確認牌数では鳴かれた河の牌を除外して副露で一度だけ数える。槍槓確認中は公開された加槓牌1枚または暗槓牌4枚を反映する。

### イベント順序

1. 打牌の discard 通知後に反応を集め、ロンを優先する。立直成立時は riichi 通知を送る。チー・ポンは meld の後に after_call で打牌を求める。
2. 暗槓・加槓は kan_declared の後に槍槓を確認する。Mリーグ仕様では暗槓への槍槓確認を省く。和了時は槓が成立せず、そのまま round_end に進む。大明槓は元の捨牌に対するロン確認を使う。
3. 成立時に meld で seat、meld_index、meld を通知する。四槓散了を槓成立直後に判定する場合はここで round_end（reason = four_kans）。それ以外の槓は dora で追加表示牌 indicator、対応するドラ tile、通常山残数 live_tiles_remaining を送り、draw（rinshan = true）を通知する。ツモ牌は本人にだけ送る。

## 局結果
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

## 割れ目（riichi-options-v6）

`match_start.rules.wareme` は[対局ルール](Rules.md)の設定値。局開始と判断要求の `state.wareme` は全席共通の抽選結果で、親が席0・出目3と4なら次のようになる。

```json
{"enabled":true,"seat":2,"multiplier":2,"method":"dice","dice":[3,4],"apply_honba":false,"apply_nagashi":false,"apply_noten":false,"big":false}
```

`method` は dice、random、fixed のいずれか。サイコロ以外の `dice` は null。`big` は大割れ目モードを示す。無効時は enabled=false、seat=null、multiplier=1、dice=null。抽選用のシードや牌山は送らない。

有効時のみ `round_end` に `wareme`、席順の追加収支 `wareme_delta`、和了・流し満貫の精算ごとの `breakdown` を付ける。各要素は受取席 `winner`、本場を除く通常支払額 `normal`、支払倍率 `factors`、実際の本場分 `honba`（以上3配列は席順）、本場・供託を除く倍率適用後の合計 `received`。既存の `payments` は倍率適用後の本場込み実支払額。供託は別途 `riichi_sticks` で示す。
