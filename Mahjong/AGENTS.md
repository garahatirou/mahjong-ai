# Mahjong 開発指針
会話は丁寧で冷静な日本語。実験施設AI風の乾いたユーモアは控えめに。
作業前に Docs/Specification.md と関連する Rules.md、Protocol.md、Replay.md を確認する。実装状況は README.md に記録する。未実装部分の簡略化を正式な裁定にしない。
Windows、C#、.NET 10。ルートで dotnet build Mahjong.sln、dotnet run --project Mahjong.Tests、dotnet run --project Mahjong.Host を実行する。
第1段階は独立したAI4プロセス。人間席は第2段階。裁定と合法手はホストが管理する。AIには席別の可視情報だけを送り、標準出力はJSON応答専用とする。
ルール変更時は境界条件、点棒と供託の合計100000点、同一シード再現性、非公開情報の漏れを検証する。牌譜とビルド生成物はコミット対象外。
