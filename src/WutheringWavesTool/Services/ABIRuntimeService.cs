using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using ABIRuntime.Abstractions;
using Haiyu.IPC.Models;
using Haiyu.Plugin.Common.LegacyMessageBox;

namespace Haiyu.Services;

public sealed class ABIRuntimeService
{
    public ABIRuntimeService? Runtime => IsRunning ? this : null;
    public bool IsRunning { get; private set; }

    public async Task<bool> QueryIsRunningAsync(CancellationToken token = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var reply = await DesktopPages.Client.CallAsync(new(FrameKind.Query, "abi", "status"), timeout.Token);
            return IsRunning = reply.Data is [1];
        }
        catch (Exception)
        {
            return IsRunning = false;
        }
    }

    public async Task<bool> Initialize(string baseDirectory)
    {
        try
        {
            await DesktopPages.Client.CallAsync(new(FrameKind.Command, "abi", "initialize"));
            return IsRunning = true;
        }
        catch (Exception)
        {
            LegacyMessageBox.ShowError(LanguageService.GetString("AbiRuntime_InitializeFailed"),
                LanguageService.GetString("Dialog_ShowError"));
            return IsRunning = false;
        }
    }

    public async Task Close()
    {
        await DesktopPages.Client.CallAsync(new(FrameKind.Command, "abi", "close"));
        IsRunning = false;
    }

    public async Task<IPrivilegedResult<R>> InvokeAsync<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] P,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] R>(
        PrivilegedServiceContract<T, P, R> contract, T request,
        IProgress<IPrivilegedProgress<P>>? progress = null, CancellationToken cancellationToken = default)
        where R : class
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(request, contract.RequestType);
        await foreach (var frame in DesktopPages.Client.ReadAsync(
            new(FrameKind.Command, "abi", contract.Operation, data), cancellationToken))
        {
            if (frame.Kind == FrameKind.Event)
                progress?.Report(new PrivilegedProgress<P>((PrivilegedStage)(frame.Revision >> 32),
                    (int)frame.Revision, frame.Error ?? "",
                    frame.Data == null ? default : JsonSerializer.Deserialize(frame.Data, contract.ProgressType)));
            else if (frame.Kind == FrameKind.Result)
                return new PrivilegedResult<R>(frame.Error == null, (int)frame.Revision, frame.Error ?? "",
                    frame.Data == null ? null : JsonSerializer.Deserialize(frame.Data, contract.ResponseType));
        }
        throw new EndOfStreamException();
    }
}
