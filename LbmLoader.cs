using System;

namespace BmArrayLoader
{
    public class LbmLoader : Loader
    {
        private int m_width;
        private int m_height;
        private int m_compressed;
        private int m_offset;
        private bool m_hasHeader;
        private bool m_hasBody;

        private const int c_headerLength = 20;
        private const int c_maxColormapLength = 3 * 256;

        public LbmLoader() : base()
        {
            m_pattern = new byte [] { 0x46, 0x4F, 0x52, 0x4D }; //LbmChunk.Form
            m_type = "LBM";
            m_offset = 0;
        }

        protected override bool LoadInternal()
        {
            m_offset = 0;
            m_width = 0;
            m_height = 0;
            m_compressed = 0;
            m_hasHeader = false;
            m_hasBody = false;
            return ReadChunks();
        }

        private bool ReadChunks()
        {
            bool status = false;
            bool first = true;
            int formEnd = m_bytes.Length;
            if (m_bytes.Length >= 12)
            {
                do
                {
                    int chunkId = ReadInt32();
                    if (first && chunkId != (int)LbmChunk.Form) //first chunk must be FORM
                    {
                        Console.WriteLine("LbmLoader ERROR: Unsupported image format found.");
                        return false;
                    }
                    int length = ReadInt32();
                    int padding = length & 1;
                    if (length < 0 || length > formEnd - m_offset)
                    {
                        Console.WriteLine("LbmLoader ERROR: Truncated chunk found.");
                        return false;
                    }

                    if (first)
                    {
                        //data following the outer FORM chunk is not part of the image
                        formEnd = m_offset + length;
                        first = false;
                    }

                    //FORM is the container of all other chunks, parsing continues inside of it
                    if (chunkId == (int)LbmChunk.Form)
                    {
                        status = ReadForm(length);
                        continue;
                    }

                    int nextChunk = m_offset + length + padding;
                    switch (chunkId)
                    {
                        case (int)LbmChunk.Bmhd:
                            status = ReadHeader(length);
                            break;

                        case (int)LbmChunk.Cmap:
                            status = ReadColormap(length);
                            break;

                        case (int)LbmChunk.Body:
                            status = ReadBody(length);
                            //BODY is optional - file might only contain color palette
                            break;

                        default:
                            status = true;
                            break;
                    }
                    m_offset = nextChunk;
                } while (status && (formEnd - m_offset >= 8));

                if (status && m_bytes.Length > formEnd + (formEnd & 1))
                    Console.WriteLine("LbmLoader INFO: Ignoring superfluous data after FORM chunk.");
            }

            return status;
        }

        private bool ReadForm(int length)
        {
            if (length < 4)
            {
                Console.WriteLine("LbmLoader ERROR: Truncated chunk found.");
                return false;
            }

            int type = ReadInt32();
            switch (type)
            {
                case (int)LbmType.Pbm:
                    return true;

                case (int)LbmType.Ilbm:
                    Console.WriteLine("LbmLoader ERROR: ILBM format not supported.");
                    return false;

                default:
                    Console.WriteLine("LbmLoader ERROR: Unknown format identifier found.");
                    return false;
            }
        }

        private bool ReadHeader(int length)
        {
            if (length != c_headerLength)
            {
                Console.WriteLine("LbmLoader ERROR: Corrupted header data found.");
                return false;
            }

            m_width = ReadInt16();
            m_height = ReadInt16();
            m_offset += 4; //skip stuff
            int depth = ReadByte();
            m_offset++; //skip stuff
            m_compressed = ReadByte();
            m_offset += 9; //skip stuff
            if (depth == 0 || depth == 8) //only palette or indexed color supported
            {
                m_hasHeader = true;
                return true;
            }
            else
            {
                Console.WriteLine("LbmLoader ERROR: Unsupported color depth found.");
                return false;
            }
        }

        private bool ReadBody(int length)
        {
            if (!m_hasHeader || m_hasBody || !IsValidSize(m_width, m_height))
            {
                Console.WriteLine("LbmLoader ERROR: Corrupted body data found.");
                return false;
            }
            m_hasBody = true;

            m_tileset.InitMaster(m_width, m_height);
            switch (m_compressed)
            {
                case (int)LbmCompression.None:
                    return ReadUncompressed(length);

                case (int)LbmCompression.ByteRun1:
                    return ReadCompressed(length);

                default:
                    Console.WriteLine("LbmLoader ERROR: Unknown compression found.");
                    return false;
            }
        }

        private bool ReadUncompressed(int length)
        {
            //lines are padded to an even number of bytes
            int lineSize = m_width + (m_width & 1);
            int paddedSize = lineSize * m_height;
            int tgtIdx = 0;

            for (int i = 0; i < Math.Min(length, paddedSize); i++)
            {
                byte value = ReadByte();
                if (i % lineSize < m_width)
                    m_tileset.Master[tgtIdx++] = value;
            }

            return CheckImage(tgtIdx, length > paddedSize);
        }

        private bool ReadCompressed(int length)
        {
            //lines are padded to an even number of bytes before compression
            int lineSize = m_width + (m_width & 1);
            int paddedSize = lineSize * m_height;
            int paddedIdx = 0;
            int tgtIdx = 0;
            int end = m_offset + length;
            bool clipped = false;

            while (m_offset < end && paddedIdx < paddedSize)
            {
                byte selector = ReadByte();
                if (selector == 128) //no operation
                    continue;

                bool literal = selector < 128;
                int count = literal ? selector + 1 : 257 - selector;
                if (count > paddedSize - paddedIdx)
                {
                    count = paddedSize - paddedIdx;
                    clipped = true;
                }

                int sourceBytes = literal ? count : 1;
                if (sourceBytes > end - m_offset)
                {
                    Console.WriteLine("LbmLoader ERROR: Corrupted body data found.");
                    return false;
                }

                byte value = 0;
                if (!literal)
                    value = ReadByte();

                for (int i = 0; i < count; i++)
                {
                    if (literal)
                        value = ReadByte();
                    if (paddedIdx % lineSize < m_width) //don't copy padding
                        m_tileset.Master[tgtIdx++] = value;
                    paddedIdx++;
                }
            }

            return CheckImage(tgtIdx, clipped || m_offset < end);
        }

        private bool CheckImage(int pixels, bool superfluous)
        {
            if (pixels != m_tileset.Master.Size)
            {
                Console.WriteLine("LbmLoader ERROR: Truncated body data found.");
                return false;
            }

            if (superfluous)
                Console.WriteLine("LbmLoader INFO: Ignoring superfluous body data.");
            return true;
        }

        private bool ReadColormap(int length)
        {
            if (length % 3 != 0 || length > c_maxColormapLength)
            {
                Console.WriteLine("LbmLoader ERROR: Corrupted palette data found.");
                return false;
            }

            for (int palIdx = 0; palIdx < length / 3; palIdx++)
            {
                m_tileset.Palette[palIdx][0] = ReadByte(); //R
                m_tileset.Palette[palIdx][1] = ReadByte(); //G
                m_tileset.Palette[palIdx][2] = ReadByte(); //B
            }
            return true;
        }

        private int ReadInt32()
        {
            int value = (m_bytes[m_offset] << 24) | (m_bytes[m_offset + 1] << 16) | (m_bytes[m_offset + 2] << 8) | m_bytes[m_offset + 3];
            m_offset += 4;
            return value;
        }

        private int ReadInt16()
        {
            int value = (m_bytes[m_offset] << 8) | m_bytes[m_offset + 1];
            m_offset += 2;
            return value;
        }

        private byte ReadByte()
        {
            byte value = m_bytes[m_offset];
            m_offset++;
            return value;
        }

        private enum LbmType : int
        {
            Ilbm = 0x494C424D,
            Pbm = 0x50424D20,
        }

        private enum LbmCompression : int
        {
            None = 0,
            ByteRun1 = 1,
        }

        private enum LbmChunk : int
        {
            Form = 0x464F524D,
            Bmhd = 0x424D4844,
            Body = 0x424F4459,
            Cmap = 0x434D4150,
        }
    }
}
