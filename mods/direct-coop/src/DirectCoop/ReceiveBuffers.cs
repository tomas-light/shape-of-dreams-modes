using System;

namespace DirectCoop
{
    internal sealed class ReceiveBuffers
    {
        // Unity polls Steam on the main thread. Give each poll its own array until
        // the next frame so a nested receive cannot overwrite unprocessed pointers.
        private readonly IntPtr[][] _buffers;
        private int _frame;
        private int _used;

        internal ReceiveBuffers(int capacity) => _buffers = new IntPtr[capacity][];

        internal IntPtr[] ForPoll(int frame, int length)
        {
            if (frame != _frame)
            {
                _frame = frame;
                _used = 0;
            }
            if (_used == _buffers.Length) return new IntPtr[length];
            ref var buffer = ref _buffers[_used++];
            if (buffer == null || buffer.Length != length) buffer = new IntPtr[length];
            return buffer;
        }
    }
}
