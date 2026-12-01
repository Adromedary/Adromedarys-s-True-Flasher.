// True Flasher - Made by Adromedary
// Device.cs - abstractions shared by the engine, the Windows disk layer and the tests.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace TrueFlasher
{
    /// <summary>A raw block device. Offsets and counts are always multiples of 4096.</summary>
    public interface IBlockDevice
    {
        long Length { get; }
        int MaxTransfer { get; }
        void Read(long offset, byte[] buf, int count);
        void Write(long offset, byte[] buf, int count);
    }

    /// <summary>A read/write failed on the media (bad or unmapped area). The test continues.</summary>
    public class MediaIOException : IOException
    {
        public int Code;
        public MediaIOException(string msg, int code) : base(msg) { Code = code; }
    }

    /// <summary>The device disappeared (unplugged, controller crashed). The test must stop.</summary>
    public class DeviceGoneException : IOException
    {
        public int Code;
        public DeviceGoneException(string msg, int code) : base(msg) { Code = code; }
    }

    /// <summary>Wraps a device and times every operation, so a front end can tell a drive that
    /// has stopped answering (fake controllers often freeze once their real flash is full)
    /// from one that is merely slow. Read from any thread.</summary>
    public sealed class IoMonitor : IBlockDevice
    {
        readonly IBlockDevice inner;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long opStartMs = -1;            // -1 = no operation in flight
        volatile string op = "";
        double lastOpSeconds;

        public IoMonitor(IBlockDevice device) { inner = device; }

        public long Length { get { return inner.Length; } }
        public int MaxTransfer { get { return inner.MaxTransfer; } }

        /// <summary>How long the operation in flight has been waiting (0 when idle).</summary>
        public double CurrentStallSeconds
        {
            get
            {
                long s = Interlocked.Read(ref opStartMs);
                return s < 0 ? 0 : (clock.ElapsedMilliseconds - s) / 1000.0;
            }
        }

        /// <summary>e.g. "write at 36.05 GB".</summary>
        public string CurrentOp { get { return op; } }

        /// <summary>Duration of the most recently finished (or failed) operation.</summary>
        public double LastOpSeconds { get { return lastOpSeconds; } }

        void Begin(string kind, long offset)
        {
            op = kind + " at " + Engine.Gb(offset);
            Interlocked.Exchange(ref opStartMs, clock.ElapsedMilliseconds);
        }

        void End()
        {
            long s = Interlocked.Exchange(ref opStartMs, -1);
            if (s >= 0) lastOpSeconds = (clock.ElapsedMilliseconds - s) / 1000.0;
        }

        public void Read(long offset, byte[] buf, int count)
        {
            Begin("read", offset);
            try { inner.Read(offset, buf, count); } finally { End(); }
        }

        public void Write(long offset, byte[] buf, int count)
        {
            Begin("write", offset);
            try { inner.Write(offset, buf, count); } finally { End(); }
        }
    }

    /// <summary>Console/progress hooks so the engine stays UI-agnostic (and testable).</summary>
    public interface IUi
    {
        void Line(string text);          // permanent line, also written to the log
        void Status(string text);        // transient progress line
        bool StopRequested();            // user pressed Q / Ctrl+C / Stop
        void Progress(int stage, double fraction, long bytes, double mbPerSec, string note); // for progress bars
    }
}
