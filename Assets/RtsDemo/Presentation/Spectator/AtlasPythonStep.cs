#if UNITY_EDITOR_WIN
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // 每次 Reset 独占一对管道。后台任务只收发字节，仿真和提交保持在主线程。
    public sealed class AtlasPythonStep
    {
        readonly AtlasLocalEnvironment environment;

        public AtlasPythonStep(uint maxTicks) : this(new AtlasLocalEnvironment(maxTicks)) { }

        internal AtlasPythonStep(AtlasLocalEnvironment environment) => this.environment = environment;

        public AtlasLocalEnvironment.Result Reset(MatchLaunchConfig config, byte seat, uint factory) =>
            Reset(config, seat, factory, Probe.Normal);

        internal enum Probe
        {
            Normal, Wait, Episode, Seat, Step, Factory, Disconnect, Timeout, Replay, Version, Illegal
        }

        internal AtlasLocalEnvironment.Result Reset(MatchLaunchConfig config, byte seat, uint factory,
            Probe probe, byte[] replay = null, Action<byte[]> capture = null, Action<int> started = null)
        {
            var root = Directory.GetParent(Application.dataPath).FullName;
            string jobName = "AtlasStep-" + Guid.NewGuid().ToString("N");
            using var job = CreateJobObjectW(IntPtr.Zero, jobName);
            if (job.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            var limits = new JobLimits { LimitFlags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<JobLimits>()))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            using var process = Process.Start(StartInfo(root, jobName, probe));
            using var input = process.StandardInput.BaseStream;
            using var output = new BinaryReader(process.StandardOutput.BaseStream);
            AtlasLocalEnvironment.Result result;
            try
            {
                int pid = Exchange(job, () =>
                {
                    if (output.ReadUInt32() != Magic) throw new InvalidDataException("Python 步进握手版本错误。");
                    return output.ReadInt32();
                }, 10000);
                started?.Invoke(pid);
                result = environment.Reset(config, seat, factory, decision =>
                {
                    var request = Encode(seat, decision);
                    var bytes = Exchange(job, () =>
                    {
                        input.Write(request, 0, request.Length);
                        if (probe == Probe.Replay) input.Write(replay, 0, replay.Length);
                        input.Flush();
                        var reply = output.ReadBytes(ReplySize);
                        if (reply.Length != ReplySize) throw new EndOfStreamException("Python 步进答复不完整。");
                        return reply;
                    }, 2000);

                    using var reader = new BinaryReader(new MemoryStream(bytes));
                    if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Python 步进答复版本错误。");
                    if (reader.ReadInt64() != decision.Episode || reader.ReadByte() != seat ||
                        reader.ReadInt32() != decision.Step || reader.ReadUInt32() != decision.FactoryId)
                        throw new InvalidDataException("答复与当前对局、席位、步号或母厂不符。");
                    ushort product = reader.ReadUInt16();
                    if (product != 0 && !decision.Input.Candidates.Contains(product))
                        throw new InvalidDataException("答复指定了候选以外的产品。");
                    if (!environment.Step(decision.Episode, decision.Step, product))
                        throw new InvalidOperationException("当前决策已失效。");
                    capture?.Invoke(bytes);
                });
            }
            finally
            {
                input.Close();
                if (!process.WaitForExit(1000))
                {
                    Stop(job);
                    if (!process.WaitForExit(1000))
                    {
                        process.Kill();
                        if (!process.WaitForExit(1000)) throw new TimeoutException("未能确认 Python 启动器退出。");
                    }
                }
            }
            if (process.ExitCode != 0 || output.BaseStream.ReadByte() != -1)
                throw new InvalidDataException("Python 步进异常退出或发出了额外答复。");
            return result;
        }

        const uint Magic = 0x31535041; // APS1，小端
        const int ReplySize = 4 + 8 + 1 + 4 + 4 + 2;

        static byte[] Encode(byte seat, AtlasLocalEnvironment.Decision decision)
        {
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            writer.Write(Magic);
            writer.Write(decision.Episode);
            writer.Write(seat);
            writer.Write(decision.Step);
            writer.Write(decision.FactoryId);
            var view = decision.Input;
            writer.Write(view.MassGeneration);
            writer.Write(view.EnergyGeneration);
            writer.Write(view.MassSpent);
            writer.Write(view.EnergySpent);
            writer.Write(view.MassStored);
            writer.Write(view.EnergyStored);
            writer.Write((byte)view.Tier);
            writer.Write((byte)view.Module);
            writer.Write(checked((ushort)view.Candidates.Count));
            foreach (ushort product in view.Candidates) writer.Write(product);
            return buffer.ToArray();
        }

        static ProcessStartInfo StartInfo(string root, string jobName, Probe probe)
        {
            string git = Path.Combine(root, ".git");
            if (File.Exists(git))
            {
                const string prefix = "gitdir: ";
                string link = File.ReadAllText(git).Trim();
                if (!link.StartsWith(prefix, StringComparison.Ordinal))
                    throw new InvalidDataException("无法定位工作树的 Git 目录。");
                git = Path.GetFullPath(Path.Combine(root, link.Substring(prefix.Length)));
            }
            string common = Path.Combine(git, "commondir");
            if (File.Exists(common)) git = Path.GetFullPath(Path.Combine(git, File.ReadAllText(common).Trim()));
            string config = Path.Combine(git, "phase3-ml-python.txt");
            string python = File.ReadAllText(config).Trim().Replace('/', '\\');
            if (!System.Text.RegularExpressions.Regex.IsMatch(python, @"^[A-Za-z]:\\.*\\Scripts\\python\.exe$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                !File.Exists(python) || !File.Exists(Path.Combine(Path.GetDirectoryName(python), "..", "pyvenv.cfg")))
                throw new InvalidDataException("本机配置须指向批准的虚拟环境 Scripts/python.exe。");

            return new ProcessStartInfo
            {
                FileName = python,
                WorkingDirectory = root,
                Arguments = $"-I -B -u -X utf8 ml/phase3/atlas_step.py \"{config}\" {jobName} {probe}",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
        }

        static T Exchange<T>(SafeFileHandle job, Func<T> transfer, int timeout)
        {
            var elapsed = Stopwatch.StartNew();
            var task = Task.Run(transfer);
            if (Task.WaitAny(new Task[] { task }, timeout) < 0 || elapsed.ElapsedMilliseconds >= timeout)
            {
                Stop(job);
                Task.WaitAny(new Task[] { task }, 1000);
                _ = task.Exception;
                throw new TimeoutException("Python 步进答复超时，本局已中止。");
            }
            return task.GetAwaiter().GetResult();
        }

        // Windows 虚拟环境的 python.exe 可能是启动器。实际解释器先加入本局作业再握手。
        static void Stop(SafeFileHandle job)
        {
            if (!TerminateJobObject(job, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string name);

        // 64 位 Windows 编辑器的 JOBOBJECT_EXTENDED_LIMIT_INFORMATION。
        [StructLayout(LayoutKind.Explicit, Size = 144)]
        struct JobLimits
        {
            [FieldOffset(16)] public uint LimitFlags;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref JobLimits limits, int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);
    }
}
#endif
