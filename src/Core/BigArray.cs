using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Minimap
{
    /// <summary>
    /// An array outside the memory the game's garbage collector looks after, for anything with a value per pixel or cell.
    /// Arrays of that size set off a collection every few they make, and each stops the whole game for 10 to 40 ms, on
    /// whichever thread they are made. Used like an array, and as safe: every index is checked. Freed by
    /// <see cref="Dispose"/> where one method makes and drops it, otherwise once nothing refers to it any more.
    /// </summary>
    internal sealed unsafe class BigArray<T> : IDisposable where T : unmanaged
    {
        private T* _at;

        internal int Length { [MethodImpl(MethodImplOptions.AggressiveInlining)] get; private set; }

        /// <summary>All zero.</summary>
        internal BigArray(int length) : this(length, true) { }

        private BigArray(int length, bool clear)
        {
            if (length < 0)
                throw new ArgumentOutOfRangeException(nameof(length));
            long bytes = (long)length * sizeof(T);
            _at = (T*)Marshal.AllocHGlobal(new IntPtr(Math.Max(1, bytes)));
            Length = length;
            BigArrays.Count(bytes);
            if (clear)
                Clear();
        }

        /// <summary>One whose contents are anything until written.</summary>
        internal static BigArray<T> Unset(int length) => new BigArray<T>(length, false);

        ~BigArray() => Free();

        public void Dispose()
        {
            Free();
            GC.SuppressFinalize(this);
        }

        private void Free()
        {
            T* at = _at;
            if (at == null)
                return;
            _at = null;
            BigArrays.Count(-(long)Length * sizeof(T));
            Length = 0; // any use from now on is out of range, not a read of freed memory
            Marshal.FreeHGlobal(new IntPtr(at));
        }

        internal ref T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if ((uint)index >= (uint)Length)
                    BigArrays.OutOfRange();
                return ref _at[index];
            }
        }

        /// <summary>Its memory, for what the engine writes into. Keep the array referred to for as long as that is used.</summary>
        internal T* Pointer => _at;

        internal Span<T> Span => new Span<T>(_at, Length);

        internal void Clear()
        {
            Span.Clear();
            GC.KeepAlive(this); // a span alone doesn't keep the memory it is over
        }

        internal void Fill(T value)
        {
            Span.Fill(value);
            GC.KeepAlive(this);
        }

        internal BigArray<T> Copy()
        {
            BigArray<T> copy = Unset(Length);
            CopyTo(copy, Length);
            return copy;
        }

        internal void CopyTo(BigArray<T> into, int count)
        {
            Span.Slice(0, count).CopyTo(into.Span);
            GC.KeepAlive(this);
            GC.KeepAlive(into);
        }

        internal T[] ToArray()
        {
            T[] array = Span.ToArray();
            GC.KeepAlive(this);
            return array;
        }

#if MINIMAP_DEV
        /// <summary>For the tests, which make their small inputs as arrays. Always a copy.</summary>
        public static implicit operator BigArray<T>(T[] array)
        {
            if (array == null)
                return null;
            BigArray<T> big = Unset(array.Length);
            array.AsSpan().CopyTo(big.Span);
            return big;
        }
#endif
    }

    internal static class BigArrays
    {
        private static long _bytes, _most;

        /// <summary>How much memory all of them hold now.</summary>
        internal static long Bytes => Interlocked.Read(ref _bytes);

        /// <summary>The most they have held since <see cref="StartCounting"/>.</summary>
        internal static long Most => Interlocked.Read(ref _most);
        internal static void StartCounting() => Interlocked.Exchange(ref _most, Bytes);

        internal static void Count(long bytes)
        {
            long now = Interlocked.Add(ref _bytes, bytes), most;
            while (now > (most = Interlocked.Read(ref _most)) && Interlocked.CompareExchange(ref _most, now, most) != most) { }
        }

        internal static void OutOfRange() => throw new IndexOutOfRangeException();
    }

    /// <summary>A list or a queue on a <see cref="BigArray{T}"/>, which grows as needed.</summary>
    internal sealed class BigList<T> : IDisposable where T : unmanaged
    {
        private BigArray<T> _items;
        private int _end, _start;

        internal BigList(int capacity = 1024) => _items = BigArray<T>.Unset(Math.Max(16, capacity));

        /// <summary>How many there are (still to be taken, if used as a queue).</summary>
        internal int Count => _end - _start;

        internal ref T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if ((uint)index >= (uint)(_end - _start))
                    BigArrays.OutOfRange();
                return ref _items[_start + index];
            }
        }

        internal void Add(T item)
        {
            if (_end == _items.Length)
                Grow();
            _items[_end++] = item;
        }

        /// <summary>The first one, which is then no longer in it.</summary>
        internal T Take()
        {
            if (_start == _end)
                BigArrays.OutOfRange();
            T item = _items[_start++];
            if (_start == _end)
                _start = _end = 0;
            return item;
        }

        /// <summary>The last one, which is then no longer in it.</summary>
        internal T Pop()
        {
            if (_start == _end)
                BigArrays.OutOfRange();
            return _items[--_end];
        }

        internal void Clear() => _start = _end = 0;

        /// <summary>Leaves only the first <paramref name="count"/>.</summary>
        internal void CutTo(int count)
        {
            if ((uint)count > (uint)Count)
                BigArrays.OutOfRange();
            _end = _start + count;
        }

        private void Grow()
        {
            if (_start > _items.Length / 2)
            {
                // Mostly taken already: what is left moves to the front.
                _items.Span.Slice(_start, _end - _start).CopyTo(_items.Span);
                _end -= _start;
                _start = 0;
                return;
            }
            BigArray<T> more = BigArray<T>.Unset((int)Math.Min(int.MaxValue / 2, Math.Max(16L, _items.Length * 2L)));
            _items.Span.Slice(_start, _end - _start).CopyTo(more.Span);
            GC.KeepAlive(more);
            _end -= _start;
            _start = 0;
            _items.Dispose();
            _items = more;
        }

        internal T[] ToArray()
        {
            T[] array = _items.Span.Slice(_start, Count).ToArray();
            GC.KeepAlive(_items);
            return array;
        }

        public void Dispose() => _items.Dispose();
    }
}
