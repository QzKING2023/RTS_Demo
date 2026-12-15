using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using RtsDemo.AI;
using UnityEngine;

namespace RtsDemo.Tests
{
    [Serializable]
    public sealed class FirstOrderRecord
    {
        public string Purpose = "DiagnosticOnly";
        public FirstOrderTrace Trace;
        public FirstOrderReport Report;
        public FirstOrderOpportunities Opportunities;
        public int Snapshots;
        public uint LastTick;
        public bool Finished;
        public int WinningTeam;
        public string DigestSha256;
        public string Sha256 { get; private set; }

        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static string Write(string path, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            stream.Write(bytes, 0, bytes.Length);
            return Hash(bytes);
        }

        public static FirstOrderRecord Save(FirstOrderEvidence evidence, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var record = new FirstOrderRecord
            {
                Trace = evidence.Trace, Report = evidence.Report,
                Opportunities = FirstOrderOpportunities.Summarize(evidence.Trace),
                Snapshots = evidence.Snapshots, LastTick = evidence.Last.Tick,
                Finished = evidence.Last.Finished, WinningTeam = evidence.Last.WinningTeam,
                DigestSha256 = Write(path + ".csv", evidence.DigestCsv())
            };
            return Load(path, Write(path + ".json", JsonUtility.ToJson(record)));
        }

        public static FirstOrderRecord Load(string path, string sha256)
        {
            // Hash the actual bytes. Unity can round a double differently when reading
            // MatchTimeSeconds, so wall-clock seconds never identify a command.
            var bytes = File.ReadAllBytes(path + ".json");
            if (Hash(bytes) != sha256) throw new InvalidDataException("Record changed: " + path);
            var record = JsonUtility.FromJson<FirstOrderRecord>(Encoding.UTF8.GetString(bytes));
            if (record?.Purpose != "DiagnosticOnly" || record.Trace?.Commands == null ||
                record.Report == null || record.Opportunities == null ||
                record.DigestSha256 != Hash(File.ReadAllBytes(path + ".csv")))
                throw new InvalidDataException("Invalid record or simulation digest: " + path);
            record.Sha256 = sha256;
            return record;
        }
    }
}
