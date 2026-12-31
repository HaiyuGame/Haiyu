using System.Security.Cryptography;
using Haiyu.IPC.Clients;
using Haiyu.IPC.Enums;
using Haiyu.IPC.Models;
using HaiyuIPCTest.Infrastructure;

namespace HaiyuIPCTest.Tests.Verification;

internal static class FileTests
{
    public static async Task RunAsync(string instance, LifeClient client, CancellationToken token)
    {
        var path = Path.GetTempFileName();
        try
        {
            var sample = "海域 IPC 测试"u8.ToArray();
            await File.WriteAllBytesAsync(path, sample, token);
            var hash = Convert.ToHexString(MD5.HashData(sample));
            var key = (await client.SnapshotAsync(token)).State.Jobs[0].Context;
            Check.That(
                !(await client.VerifyAsync("unknown", path, hash, token)).Accepted,
                "拒绝未知游戏通道"
            );
            Check.That(
                !(await client.VerifyAsync(key, path, "invalid", token)).Accepted,
                "拒绝无效校验值"
            );
            using var observer = new LifeClient(instance);
            await using var events = observer.WatchAsync(token).GetAsyncEnumerator();
            await events.MoveNextAsync();
            async Task<JobState> Wait(Guid id, JobPhase target)
            {
                while (await events.MoveNextAsync())
                {
                    var job = events.Current.Jobs.Single(j => j.Context == key);
                    if (job.JobId == id && job.Phase == target)
                        return job;
                }
                throw new InvalidOperationException("事件通道提前关闭");
            }
            async Task<Guid> Submit(string md5)
            {
                var reply = await client.VerifyAsync(key, path, md5, token);
                if (!reply.Accepted)
                    throw new InvalidOperationException(reply.Error);
                return reply.State.Jobs.Single(j => j.Context == key).JobId;
            }
            var verified = await Wait(await Submit(hash), JobPhase.Verified);
            Check.That(verified.Bytes == sample.Length, "跨进程校验字节数一致");
            await Wait(await Submit(new string('0', 32)), JobPhase.NeedsRepair);
            Check.That(
                (await File.ReadAllBytesAsync(path, token)).SequenceEqual(sample),
                "发现损坏后不写回"
            );

            // 扩大临时文件，留出暂停和取消的时间。
            using (var file = File.OpenWrite(path))
                file.SetLength(128L * 1024 * 1024);
            Guid id;
            using (var submitter = new LifeClient(instance))
            {
                var submitted = await submitter.VerifyAsync(key, path, hash, token);
                id = submitted.State.Jobs.Single(job => job.Context == key).JobId;
                Check.That(
                    (await submitter.ControlAsync(LifeAction.Pause, id, token)).Accepted,
                    "暂停校验"
                );
            }
            await Wait(id, JobPhase.Paused);
            // 提交任务的连接已经关闭，新的前台仍应能获取并控制原任务。
            using var restored = new LifeClient(instance);
            var snapshot = await restored.SnapshotAsync(token);
            Check.That(
                snapshot.State.Jobs.Any(job => job.JobId == id && job.Phase == JobPhase.Paused),
                "前台断开后新客户端找回原任务"
            );
            Check.That(!(await client.ExitIfIdleAsync(token)).Accepted, "有任务时拒绝退出");
            Check.That(
                !(await client.VerifyAsync(key, path, hash, token)).Accepted,
                "同通道拒绝重复提交"
            );
            Check.That(
                (await restored.ControlAsync(LifeAction.Resume, id, token)).Accepted,
                "恢复校验"
            );
            Check.That(
                (await restored.ControlAsync(LifeAction.Cancel, id, token)).Accepted,
                "取消校验"
            );
            await Wait(id, JobPhase.Cancelled);
            Check.That(
                !(await restored.ControlAsync(LifeAction.Resume, id, token)).Accepted,
                "已取消的任务无法恢复"
            );
        }
        finally
        {
            File.Delete(path);
        }
    }
}
