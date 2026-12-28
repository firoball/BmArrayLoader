using System;

namespace BmArrayLoader
{
    public class PcxLoader : Loader
    {
        private int m_width;
        private int m_bytesPerLine;
        private int m_height;
        private int m_offset;

        private const byte c_palette = 0x0C;
        private const byte c_manufacturer = 0x0A;
        private const byte c_version = 5;

        public PcxLoader() : base()
        {
            m_pattern = new byte [] { c_manufacturer, c_version };
            m_type = "PCX";
            m_offset = 0;
        }

        protected override bool LoadInternal()
        {
            m_offset = 0;
            return ReadHeader();
        }

        private bool ReadHeader()
        {
            int length = 128;
            if (m_offset + length <= m_bytes.Length)
            {
                if (ReadByte() == c_manufacturer && ReadByte() == c_version)
                {
                    m_offset++; //skip encoding
                    byte bpp = ReadByte();
                    int minX = ReadInt16();
                    int minY = ReadInt16();
                    int maxX = ReadInt16();
                    int maxY = ReadInt16();
                    m_offset += 4; //skip DPI
                    m_offset += 48; //skip 16 color palette
                    m_offset++; //skip reserved
                    byte planes = ReadByte();
                    m_bytesPerLine = ReadInt16(); //padded image width
                    m_offset += 2; //skip palette info
                    m_offset += 4; //skip scrolling info
                    m_offset += 54; //skip padding

                    int width = maxX - minX + 1;
                    int height = maxY - minY + 1;
                    if (bpp == 8 && planes == 1)
                    {
                        if (!IsValidSize(width, height) || m_bytesPerLine < width)
                        {
                            Console.WriteLine("PcxLoader ERROR: Corrupted header data found.");
                            return false;
                        }

                        m_width = width;
                        m_height = height;
                        return ReadBody();
                    }
                }
                Console.WriteLine("PcxLoader ERROR: Unsupported image format found.");
                return false;
            }
            else
            {
                Console.WriteLine("PcxLoader ERROR: Corrupted header data found.");
                return false;
            }
        }

        private bool ReadBody()
        {
            m_tileset.InitMaster(m_width, m_height);
            int tgtIdx = 0;
            int paddedIdx = 0;
            int paddedSize = m_height * m_bytesPerLine;
            byte value;
            bool clipped = false;
            while (paddedIdx < paddedSize)
            {
                int count = 1;
                value = ReadByte();
                if (value > 192) //run length marker
                {
                    count = value & 0x3F;
                    value = ReadByte();
                    if (count > paddedSize - paddedIdx)
                    {
                        count = paddedSize - paddedIdx;
                        clipped = true;
                    }
                }

                for (int i = 0; i < count; i++)
                {
                    if (paddedIdx % m_bytesPerLine < m_width) //don't copy padding
                        m_tileset.Master[tgtIdx++] = value;
                    paddedIdx++;
                }
            }

            if (clipped)
                Console.WriteLine("PcxLoader INFO: Ignoring superfluous image data.");
            return ReadPalette();
        }

        private bool ReadPalette()
        {
            int length = 3 * 256;
            int lastPosition = m_bytes.Length - length - 1;

            //the palette follows the image data or else is located at the end of the file
            if (m_offset <= lastPosition && m_bytes[m_offset] != c_palette && m_bytes[lastPosition] == c_palette)
            {
                Console.WriteLine("PcxLoader INFO: Ignoring superfluous data before palette.");
                m_offset = lastPosition;
            }

            if (m_offset <= lastPosition && ReadByte() == c_palette)
            {
                int palIdx = 0;
                for (int i = length; i > 0; i -= 3)
                {
                    m_tileset.Palette[palIdx][0] = ReadByte(); //R
                    m_tileset.Palette[palIdx][1] = ReadByte(); //G
                    m_tileset.Palette[palIdx][2] = ReadByte(); //B
                    palIdx++;
                }

                if (m_offset < m_bytes.Length)
                    Console.WriteLine("PcxLoader INFO: Ignoring superfluous data after palette.");
                return true;
            }

            Console.WriteLine("PcxLoader ERROR: Corrupted palette data found.");
            return false;
        }

        private int ReadInt16()
        {
            int value = (m_bytes[m_offset + 1] << 8) | m_bytes[m_offset];
            m_offset += 2;
            return value;
        }

        private byte ReadByte()
        {
            byte value = m_bytes[m_offset];
            m_offset++;
            return value;
        }


    }
}
