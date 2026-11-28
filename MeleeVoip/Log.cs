namespace MeleeVoip;

public static class Log {
    static readonly object _lock = new();
    public static bool Verbose { get; set; }

    public static void Info(string msg) => Write(ConsoleColor.Gray, "info", msg);
    public static void Ok(string msg) => Write(ConsoleColor.Green, " ok ", msg);
    public static void Warn(string msg) => Write(ConsoleColor.Yellow, "warn", msg);
    public static void Error(string msg) => Write(ConsoleColor.Red, "err ", msg);
    public static void Debug(string msg) {
        if (Verbose) Write(ConsoleColor.DarkGray, "dbg ", msg);
    }

    // no tag or timestamp
    public static void Basic(string msg) {
        lock (_lock) Console.WriteLine(msg);
    }

    static void Write(ConsoleColor color, string tag, string msg) {
        lock (_lock) {
            var prev = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.Write($"[{DateTime.Now:HH:mm:ss} {tag}] ");
            Console.ForegroundColor = prev;
            Console.WriteLine(msg);
        }
    }
}
