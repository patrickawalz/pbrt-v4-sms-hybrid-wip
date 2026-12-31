// Port of Intel Open Path Guiding Library (Open PGL), openpgl/data/SampleContainerInternal.h
// Copyright 2023 Intel Corporation
// SPDX-License-Identifier: Apache-2.0
//
// (The iterator of the C++ container is a pointer into m_data; here the code that walks a container indexes data() instead.)

using static openpgl.Common;

namespace openpgl
{
    public class ContainerInternal<Type> where Type : struct
    {
        public Type[] data()
        {
            return m_data;
        }

        public void reserve(ulong size)
        {
            if (size > m_maxSize)
            {
                m_data = new Type[size];
                m_maxSize = size;
            }
        }

        public ulong capacity()
        {
            return m_maxSize;
        }

        public ulong size()
        {
            return m_size;
        }

        public void resize(ulong size)
        {
            reserve(size);
            m_size = size;
        }

        public void clear()
        {
            m_size = 0;
        }

        public ref Type this[ulong idx]
        {
            get
            {
                OPENPGL_ASSERT(m_data != null);
                OPENPGL_ASSERT(m_size > 0);
                OPENPGL_ASSERT(idx < m_size);
                return ref m_data[idx];
            }
        }

        Type[] m_data = null;
        ulong m_size = 0;
        ulong m_maxSize = 0;
    }
}
