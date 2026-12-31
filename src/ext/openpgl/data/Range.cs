// Port of Intel Open Path Guiding Library (Open PGL), openpgl/data/Range.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System.IO;
using static openpgl.Common;

namespace openpgl
{
    public struct Range
    {
        public ulong m_begin;
        public ulong m_end;
        // (OPENPGL_RADIANCE_CACHES || OPENPGL_VSP_GUIDING: the range of the zero value samples)
        public ulong m_is_begin;
        public ulong m_is_end;

        public Range(ulong begin, ulong end)
        {
            m_begin = begin;
            m_end = end;
            m_is_begin = 0;
            m_is_end = 0;
        }

        public ulong sizeZeroValueSamples()
        {
            OPENPGL_ASSERT((long)m_is_end - (long)m_is_begin >= 0);
            return m_is_end - m_is_begin;
        }

        public ulong size()
        {
            OPENPGL_ASSERT((long)m_end - (long)m_begin >= 0);
            return m_end - m_begin;
        }

        public void reset()
        {
            m_begin = 0;
            m_end = 0;
            m_is_begin = 0;
            m_is_end = 0;
        }

        public void serialize(BinaryWriter os)
        {
            os.Write(m_begin);
            os.Write(m_end);
            os.Write(m_is_begin);
            os.Write(m_is_end);
        }

        public void deserialize(BinaryReader stream)
        {
            m_begin = stream.ReadUInt64();
            m_end = stream.ReadUInt64();
            m_is_begin = stream.ReadUInt64();
            m_is_end = stream.ReadUInt64();
        }

        public bool Equals(Range b)
        {
            bool equal = true;
            if (m_begin != b.m_begin || m_end != b.m_end || m_is_begin != b.m_is_begin || m_is_end != b.m_is_end)
            {
                equal = false;
            }
            return equal;
        }

        public bool isValid()
        {
            bool valid = true;
            valid = valid && m_end >= m_begin;
            return valid;
        }
    }
}
