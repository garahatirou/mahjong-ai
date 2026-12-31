using System.Text;
using System.Text.Json;

if (!AppContext.TryGetSwitch("Mahjong.SingleFile", out var embedded) || !embedded)
{
    // Read redirected UTF-8 streams explicitly; consume an optional initial BOM.
    Console.SetIn(new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false), true));
    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
}
var player = new StrongPlayer();
while (Console.ReadLine() is string line)
{
    using var message = JsonDocument.Parse(line);
    var root = message.RootElement;
    if (root.GetProperty("type").GetString() == "match_end") return;
    if (player.Receive(root) is Choice choice)
        Console.WriteLine(JsonSerializer.Serialize(new Response(root.GetProperty("request_id").GetInt32(), choice.id)));
}
