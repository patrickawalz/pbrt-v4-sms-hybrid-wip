// tbb::concurrent_vector as Open PGL uses it (Intel oneTBB, Apache-2.0): a vector that several threads may grow at once and whose elements never move,
// so that a reference to an element stays valid while other threads push. The elements are kept in chunks of a fixed size.

using System;
using System.Threading;

namespace openpgl
{
    public class ConcurrentVector<Type> where Type : struct
    {
        const int ChunkBits = 12;
        const int ChunkSize = 1 << ChunkBits;
        const int ChunkMask = ChunkSize - 1;

        public void push_back(in Type value)
        {
            ulong idx = grow_by(1);
            this[idx] = value;
        }

        // Adds `count` default elements at the end; returns the index of the first of them (the C++ returns the iterator to it)
        public ulong grow_by(ulong count)
        {
            long end = Interlocked.Add(ref m_size, (long)count);
            ensure((ulong)end);
            return (ulong)end - count;
        }

        void ensure(ulong size)
        {
            ulong chunksNeeded = (size + ChunkMask) >> ChunkBits;
            if (chunksNeeded <= (ulong)Volatile.Read(ref m_numChunks))
            {
                return;
            }
            lock (m_lock)
            {
                Type[][] chunks = m_chunks;
                if (chunksNeeded > (ulong)chunks.Length)
                {
                    Type[][] grown = new Type[Math.Max((int)chunksNeeded, chunks.Length * 2)][];
                    Array.Copy(chunks, grown, m_numChunks);
                    chunks = grown;
                }
                for (int i = m_numChunks; i < (int)chunksNeeded; i++)
                {
                    chunks[i] = new Type[ChunkSize];
                }
                m_chunks = chunks;
                Volatile.Write(ref m_numChunks, (int)chunksNeeded);
            }
        }

        public void reserve(ulong size)
        {
            ensure(size);
        }

        public void resize(ulong size)
        {
            ensure(size);
            ulong old = (ulong)m_size;
            for (ulong i = old; i < size; i++)
            {
                this[i] = default(Type);
            }
            m_size = (long)size;
        }

        public ulong size()
        {
            return (ulong)Volatile.Read(ref m_size);
        }

        public ulong capacity()
        {
            return (ulong)m_numChunks << ChunkBits;
        }

        public void clear()
        {
            m_size = 0;
        }

        public ref Type this[ulong idx]
        {
            get
            {
                return ref m_chunks[idx >> ChunkBits][idx & ChunkMask];
            }
        }

        // (std::sort over begin() to end())
        public void sort(Comparison<Type> comparison)
        {
            ulong n = size();
            Type[] copy = new Type[n];
            for (ulong i = 0; i < n; i++)
            {
                copy[i] = this[i];
            }
            Array.Sort(copy, comparison);
            for (ulong i = 0; i < n; i++)
            {
                this[i] = copy[i];
            }
        }

        readonly object m_lock = new object();
        Type[][] m_chunks = new Type[4][];
        int m_numChunks = 0;
        long m_size = 0;
    }
}
