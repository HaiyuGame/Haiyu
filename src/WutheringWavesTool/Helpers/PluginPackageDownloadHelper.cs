using System;
using System.Collections.Generic;
using System.Text;

namespace Haiyu.Helpers;

/// <summary>
/// 从服务器获取增强包和Web内核修复版本
/// </summary>
public static class PluginPackageDownloadHelper
{
    /// <summary>
    /// ABI 扩展包
    /// </summary>
    public static string ABIDownloadUrl => "https://fast.haiyu.party/plugin/Haiyu.ABI.zip";

    /// <summary>
    /// WebCore旧版本
    /// </summary>
    public static string WebCoreDownloadUrl => "https://fast.haiyu.party/plugin/FixWebView.zip";


}
