using System;
using System.IO;
using System.Threading.Tasks;

namespace ExecutionPlan.Core
{
    // Decodes the next block on another core while the parser works on this one: decoding is a sixth of a big file's
    // parse. Only for the XmlReader, which asks for blocks; the caller's reader is left open
    internal sealed class ReadAhead : TextReader
    {
        private const int Block = 1 << 15; // 64 KB, below the large object heap

        private readonly TextReader _inner;
        private char[] _block = new char[Block], _next;
        private int _at, _length;
        private Task<int> _reading; // The block on its way into _next, null when there is none

        public ReadAhead(TextReader inner)
        {
            _inner = inner;
            Take(inner.ReadBlock(_block, 0, Block));
        }

        public override int Read(char[] buffer, int index, int count)
        {
            if (_at == _length && _reading != null)
            {
                var length = _reading.GetAwaiter().GetResult(); // What the reading threw, as if thrown here
                var read = _next;
                _next = _block;
                _block = read;
                Take(length);
            }
            var n = Math.Min(count, _length - _at);
            Array.Copy(_block, _at, buffer, index, n);
            _at += n;
            return n;
        }

        // _block holds that many characters; a full one has another after it
        private void Take(int length)
        {
            _at = 0;
            _length = length;
            _reading = null;
            if (length < Block) return;
            if (_next == null) _next = new char[Block];
            _reading = Task.Run(() => _inner.ReadBlock(_next, 0, Block));
        }

        protected override void Dispose(bool disposing)
        {
            // The caller closes its reader next: not while it is being read
            try { _reading?.Wait(); }
            catch (AggregateException) { } // A block nobody asks for any more
            base.Dispose(disposing);
        }
    }
}
