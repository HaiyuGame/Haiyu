using System;
using System.Collections.Generic;
using System.Text;

namespace Haiyu.Plugin.Models;

public class DownloadFileInfo
{
    public string DownloadUrl { get; init; }

    public string LocalFileName { get; init; }
}

public class DownloadFileDoneInfo
{
    public string? LocalFilePath { get; init; }

    public bool IsSuccess { get; init; }
}
