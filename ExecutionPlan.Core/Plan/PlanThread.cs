using System;
using System.Collections.Generic;

namespace ExecutionPlan.Core
{
    // Counters of RunTimeCountersPerThread: an operator's figure is the threads' sum, elapsed the slowest thread's.
    // With granted and used memory (KB, SQL Server 2016), columnstore segments, rows aggregated in the scan
    // Not read: page server counters (Azure Hyperscale), HPC offload, when and where a thread ran
    public enum ThreadCounter
    {
        Rows, RowsRead, Batches, Rebinds, Rewinds, EndOfScans, Executions, LogicalReads, PhysicalReads, ReadAheads,
        LobLogicalReads, LobPhysicalReads, LobReadAheads, Scans, ElapsedMs, CpuMs, RowRequalifications,
        InputMemoryGrant, OutputMemoryGrant, UsedMemoryGrant, SegmentReads, SegmentSkips, LocallyAggregatedRows,
    }

    // One thread's counters, null where it writes none. Unpacked when asked for (PlanOperator.Threads): the model keeps them as bytes
    public sealed class PlanThread
    {
        private readonly long[] _values; // By counter
        private readonly int _written; // A bit per counter written
        private PlanThread(int thread, int written, long[] values) { Thread = thread; _written = written; _values = values; }
        // @Thread: 0 is a serial operator's thread or a parallel one's coordinator
        public int Thread { get; }
        public long? this[ThreadCounter c] => (_written >> (int)c & 1) != 0 ? _values[(int)c] : (long?)null;

        // The threads ThreadPacker packed, in the plan's order
        internal static PlanThread[] Unpack(byte[] data)
        {
            var threads = new List<PlanThread>();
            int at = 0, written = 0, nonZero = 0;
            while (at < data.Length)
            {
                var head = ThreadPacker.Read(data, ref at);
                if ((head & 1) == 0)
                {
                    written = (int)ThreadPacker.Read(data, ref at);
                    nonZero = (int)ThreadPacker.Read(data, ref at);
                }
                var values = new long[ThreadPacker.Counters];
                for (var c = 0; c < values.Length; c++)
                    if ((nonZero >> c & 1) != 0) values[c] = ThreadPacker.UnZig(ThreadPacker.Read(data, ref at));
                threads.Add(new PlanThread((int)(head >> 1), written, values));
            }
            return threads.ToArray();
        }
    }

    // Packs an operator's threads into bytes: a parallel plan has tens of thousands, with small numbers and many zeros.
    // A thread: its number shifted left with a bit for "same counters as before" (most write the same), else bit sets
    // of the written and non-zero ones; then the non-zero values. Numbers in 7-bit groups, low first
    internal sealed class ThreadPacker
    {
        internal const int Counters = 23; // ThreadCounter's
        private byte[] _buffer = new byte[256];
        private int _length, _count, _written = -1, _nonZero = -1;

        public void Reset() { _length = 0; _count = 0; _written = -1; _nonZero = -1; }

        // A thread's counters: written tells which of byCounter it writes, nonZero which of those are not 0
        public void Add(int thread, int written, int nonZero, long[] byCounter)
        {
            var same = written == _written && nonZero == _nonZero;
            Write((ulong)(uint)thread << 1 | (same ? 1UL : 0));
            if (!same)
            {
                Write((uint)written);
                Write((uint)nonZero);
                _written = written;
                _nonZero = nonZero;
            }
            for (int z = nonZero, c = 0; z != 0; z >>= 1, c++)
                if ((z & 1) != 0) Write(Zig(byCounter[c]));
            _count++;
        }

        // Packed threads when there are at least two (one thread's are the operator's own), or one with one; else null
        public byte[] ToArray(bool one = false)
        {
            if (_count < (one ? 1 : 2)) return null;
            var data = new byte[_length];
            Buffer.BlockCopy(_buffer, 0, data, 0, _length);
            return data;
        }

        private void Write(ulong v)
        {
            if (_length + 10 > _buffer.Length) Array.Resize(ref _buffer, _buffer.Length * 2);
            for (; v >= 0x80; v >>= 7) _buffer[_length++] = (byte)(v | 0x80);
            _buffer[_length++] = (byte)v;
        }

        // The rows of every worker thread (Thread > 0) that writes them, without unpacking the rest
        internal static long[] WorkerRows(byte[] data)
        {
            var rows = new List<long>();
            int at = 0, written = 0, nonZero = 0;
            while (at < data.Length)
            {
                var head = Read(data, ref at);
                if ((head & 1) == 0)
                {
                    written = (int)Read(data, ref at);
                    nonZero = (int)Read(data, ref at);
                }
                for (var c = 0; c < Counters; c++)
                {
                    if ((nonZero >> c & 1) == 0) continue;
                    var v = Read(data, ref at);
                    if (c == (int)ThreadCounter.Rows && head >> 1 > 0) rows.Add(UnZig(v));
                }
                // A worker that wrote 0 rows
                if (head >> 1 > 0 && (written >> (int)ThreadCounter.Rows & 1) != 0 && (nonZero >> (int)ThreadCounter.Rows & 1) == 0) rows.Add(0);
            }
            return rows.ToArray();
        }

        internal static ulong Read(byte[] data, ref int at)
        {
            ulong v = 0;
            for (var shift = 0; ; shift += 7)
            {
                var b = data[at++];
                v |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80) return v;
            }
        }

        private static ulong Zig(long v) => (ulong)((v << 1) ^ (v >> 63));
        internal static long UnZig(ulong v) => (long)(v >> 1) ^ -(long)(v & 1);
    }
}
