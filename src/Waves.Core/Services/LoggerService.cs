using Waves.Core.Models.Options;

namespace Waves.Core.Services;

public delegate void LogMessageHandler(ILogger logger, LogMessage logMessage);

public partial class LoggerService
{
    [GeneratedRegex(
        @"^(?<time>\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}\.\d{3}\s+[+-]\d{2}:\d{2})\s+\[(?<level>ERR|WRN|INF|DBG|TRC)\]\s+(?<message>[^\r\n]+)$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 200
    )]
    private static partial Regex LogLineRegex();

    public ILogger ILogger { get; private set; }
    public CoreLogOption Option { get; internal set; }

    public LogMessageHandler? logmessageHandler;
    private string _loggerFolder;

    public event LogMessageHandler LogMessageOutput
    {
        add => logmessageHandler += value;
        remove => logmessageHandler -= value;
    }

    public void InitLogger(
        string file,
        RollingInterval time,
        int fileMax = 5120,
        int fileSizeLimitBytes = 10485760,
        CoreLogOption logOption = null
    )
    {
        this._loggerFolder = Path.GetDirectoryName(file) ?? "";
        if (logOption == null)
            this.Option = new CoreLogOption()
            {
                EnableError = true,
                EnableWran = true,
                EnableInfo = true,
            };
        else
            this.Option = logOption;
        Serilog.ILogger Applogger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Async(v =>
            {
                v.File(
                    $"{file}",
                    rollingInterval: time,
                    retainedFileCountLimit: fileMax,
                    rollOnFileSizeLimit: true,
                    fileSizeLimitBytes: fileSizeLimitBytes,
                    retainedFileTimeLimit: TimeSpan.FromDays(15)
                );
            })
            .CreateLogger();
        this.ILogger = Applogger;
    }

    public void WriteInfo(string message)
    {
        if (!this.Option.EnableInfo)
            return;
        var dateTime = DateTime.Now;
        ILogger?.Information($"{dateTime.ToString("G")}：{message}");
        logmessageHandler?.Invoke(ILogger, new() { DateTime = dateTime, Message = message });
    }

    public void WriteError(string message)
    {
        if (!this.Option.EnableError)
            return;
        var dateTime = DateTime.Now;
        ILogger?.Error($"{dateTime.ToString("G")}：{message}");
        logmessageHandler?.Invoke(ILogger, new() { DateTime = dateTime, Message = message });
    }

    public void WriteWarning(string message)
    {
        if (!this.Option.EnableWran)
            return;
        var dateTime = DateTime.Now;
        ILogger?.Warning($"{dateTime.ToString("G")}：{message}");
        logmessageHandler?.Invoke(ILogger, new() { DateTime = dateTime, Message = message });
    }

    public async Task<List<LogFileHeader>?> GetLogsFileListAsync()
    {
        if (!Directory.Exists(this._loggerFolder))
            return null;
        var today = DateTime.Today.ToString("yyyyMMdd");
        var dateRegex = new Regex(@"(?<!\d)(?<date>\d{8})(?!\d)", RegexOptions.Compiled);

        var files = Directory
            .EnumerateFiles(this._loggerFolder, "*.log", SearchOption.AllDirectories)
            .Where(file =>
            {
                var name = Path.GetFileName(file);
                var m = dateRegex.Match(name);
                if (!m.Success)
                    return false;
                return m.Groups["date"].Value != today;
            })
            .Select(x => new LogFileHeader()
            {
                FileName = System.IO.Path.GetFileName(x),
                FilePath = x,
            })
            .ToList();
        return files;
    }

    public async Task<List<LogMessage>?> GetLogsAsync(string filePath)
    {
        if (!Directory.Exists(this._loggerFolder))
            return null;
        List<LogMessage> msgs = new();
        using var fileContent = File.OpenRead(filePath);
        using var fileReader = new StreamReader(fileContent);
        string? line;
        while ((line = await fileReader.ReadLineAsync()) is not null)
        {
            if (TryParse(line, out var time, out var level, out var message))
            {
                if (
                    !DateTime.TryParse(time, out var targetTime)
                    || level == null
                    || message == null
                )
                    continue;
                msgs.Add(
                    new()
                    {
                        Type = level,
                        Message = message,
                        DateTime = targetTime,
                    }
                );
            }
        }
        return msgs;
    }

    public bool TryParse(string line, out string? time, out string? level, out string? message)
    {
        time = level = message = null;

        Match match = LogLineRegex().Match(line);
        if (!match.Success)
            return false;

        time = match.Groups["time"].Value;
        level = match.Groups["level"].Value;
        message = match.Groups["message"].Value;
        return true;
    }
}
