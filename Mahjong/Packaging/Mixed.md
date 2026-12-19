## 混成対局

Python と Node.js を用意し、Start.html があるフォルダーで次を実行します。付属の Python、JavaScript、C# のサンプルが対局します。自動検出できなければ [scripts.json](../Config/scripts.json) の該当席に `"runtime": "D:/Tools/Python/python.exe"` のように実際のパスを追加してください。

```powershell
.\App\Mahjong.Host.exe Config/scripts.json 100
```

自作版を試すときは設定ファイルを別名でコピーし、該当する module を MyBotPy/player.py または MyBotJS/player.js に書き換えます。
