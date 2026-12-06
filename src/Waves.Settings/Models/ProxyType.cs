using System;
using System.Collections.Generic;
using System.Text;

namespace Waves.Settings.Models;

/// <summary>
/// API 代理模式
/// </summary>
public enum ProxyType
{
    Null,
    System,
    Sockets5,
    Https,
}
