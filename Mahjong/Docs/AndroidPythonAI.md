# Android Python AI

タイトルの「AI管理」からAI 1～3の表示名とモジュールを指定できる。「対局設定」でAI4人（観戦）を選ぶとAI 4も設定できる。内蔵 BasicAI、内蔵 StrongAI、同梱の Python BasicAI、端末上の Python ファイルを混在させられる。「設定する」で選択内容を端末に保存し、新しい対局に適用する。

「接続テスト」は現在の対局ルールで対象AIだけを独立した模擬局に参加させ、2回の合法な応答を確認する。全席テストでは設定中の3席または4席を順番に検証する。テスト結果と経過時間、失敗時の情報を席ごとに表示し、対局の成績・牌譜・再開用データには反映しない。

外部の Python AI は CPython 3.14.11 の席別サブインタープリターで実行する。端末内に Python のインストールや通信サーバーは不要。Python側には [JSON Lines v1](Protocol.md) と同じ席別メッセージを辞書として渡す。Android版では `on_message` を呼び出して応答を受け取る。

```python
def on_message(message):
    if message['type'] != 'action_request':
        return None
    action = message['legal_actions'][0]
    return {
        'type': 'action_response',
        'request_id': message['request_id'],
        'action_id': action['id'],
    }
```

単独の `.py` はそのファイル内に関数を置く。複数の Python ファイルを利用する場合は ZIP の直下に `player.py` を置き、他のファイルを同梱する。純粋 Python の依存モジュールは ZIP 内に含められる。ネイティブ拡張の追加インストールには対応していない。

既存の Windows 向け `player.py` は標準入出力ループを使うため、Android向けには薄いエントリーポイントを追加する。Python BasicAI の Android 用エントリーポイントは `Mahjong.BasicAI.Python/android_player.py` にあり、同じ `strategy.py` と `mahjong.py` を共有する。`Mahjong.Android/PreparePython.ps1` はサンプルを `obj/python-android/basic-ai.zip` に生成する。

ホストは従来の応答ID・合法手検証を実行する。「対局設定」の「AI障害時」が本番の場合は、起動エラー・Python の例外・不正な応答・期限超過を障害として記録し、該当席を以降の代行に切り替える。該当席は対局ごとに一度だけ9,000点を支払い、他の3席が各3,000点を受け取る。開始時の障害の罰点は配牌前、局中の障害の罰点は局精算後に適用する。テストの場合は障害発生時に対局を中断する。通常の Python コードの実行時間は5秒の追跡による期限チェックで制限する。ネイティブ処理やブロックする処理は安全に強制停止できず、戻った時点で期限超過を検出する。Python AI のコードはアプリ内で実行されるため、信頼できるファイルを選択する。

再開時には対局開始時のモジュールのコピーと、確定済みの人間・外部AIの判断を使って対局状態を再現する。本番モードでは内蔵AIの判断と障害発生箇所も保存し、罰点・代行を含む対局状態を再現する。外部AIにも過去の席別メッセージを送り直す。外部AI自身が乱数や時刻、外部ファイルに依存する場合、再開後の将来の判断まで同一になることは保証しない。
