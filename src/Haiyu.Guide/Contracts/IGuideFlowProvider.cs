using Haiyu.Guide.Models;

namespace Haiyu.Guide.Contracts;

/// <summary>
/// 宿主侧提供的指引流程数据源接口，实现前后端彻底解耦。
/// </summary>
public interface IGuideFlowProvider
{
    /// <summary>
    /// 返回所有需要注册到指引服务中的流程定义。
    /// </summary>
    IEnumerable<GuideFlowDescriptor> GetFlows();
}
