using MeleeVoip;
using MeleeVoip.Audio;

string configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
int? port = null;
var positional = new List<string>();

// audio devices will just be defaults unless the user changes it explicitly
string? mode = null;
string? address = positional.ElementAtOrDefault(1);

// nothing passed in, so ask
if (mode == null) {
    Console.Write("Host or join? [h/j]: ");
    var answer = Console.ReadLine()?.Trim().ToLowerInvariant();
    if (answer is "j" or "join") {
        mode = "join";
        Console.Write("Address to join: ");
        address = Console.ReadLine()?.Trim();
    } else {
        mode = "host";
    }
}

using var voipProgram = new VoipProgram(configPath);

Console.CancelKeyPress += (_, e) => {
    e.Cancel = true;
    voipProgram.Stop();
};

var input = new Thread(() => {
    while (true) {
        var line = Console.ReadLine();
        if (line == null) return;
        voipProgram.Enqueue(line);
    }
}) { 
    IsBackground = true, Name = "Console input" 
};
input.Start();

try {
    voipProgram.Run(mode == "join" ? address : null, port);
} catch (Exception e) {
    Log.Error(e.Message);
    Log.Debug(e.ToString());
    return 1;
}

return 0;
