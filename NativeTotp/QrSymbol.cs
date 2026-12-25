// SPDX-License-Identifier: MIT
using System;
using System.Drawing;

namespace NativeTotp
{
    // QR Model 2, byte mode, error correction level M. Coordinates are [x,y].
    internal sealed class QrSymbol
    {
        internal const int MaxBytes = 2331;
        private static readonly int[] Ecc = {0,10,16,26,18,24,16,18,22,22,26,30,22,22,24,24,28,28,26,26,26,
            26,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28,28};
        private static readonly int[] Blocks = {0,1,1,1,2,2,4,4,4,5,5,5,8,9,9,10,10,11,13,14,16,
            17,17,18,20,21,23,25,26,28,29,31,33,35,37,38,40,43,45,47,49};
        private readonly int version, size;
        private readonly bool[,] fixedCell, dark;
        private int free;

        private QrSymbol(int v)
        {
            version = v;
            size = 17 + 4*v;
            free = size*size;
            fixedCell = new bool[size,size];
            dark = new bool[size,size];
            for (int i = 0; i < size; i++)
            {
                Mark(i,6,i%2 == 0);
                Mark(6,i,i%2 == 0);
            }
            Pattern(3,3,true);
            Pattern(3,size-4,true);
            Pattern(size-4,3,true);
            if (v >= 2)
            {
                int n = 2 + v/7;
                int step = v == 32 ? 26 : 2*((size-13 + 2*n-3)/(2*n-2));
                int[] pos = new int[n];
                pos[0] = 6;
                for (int i = 1; i < n; i++) pos[i] = size-7-step*(n-1-i);
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                        if (!((i == 0 && (j == 0 || j == n-1)) || (j == 0 && i == n-1)))
                            Pattern(pos[i],pos[j],false);
            }
            if (v >= 7)
            {
                int versionBits = Bch(v,12,0x1F25);
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((versionBits >> i) & 1) != 0;
                    Mark(size-11+i%3,i/3,bit);
                    Mark(i/3,size-11+i%3,bit);
                }
            }
            Format(0);
        }

        private void Mark(int x, int y, bool ink)
        {
            if (!fixedCell[x,y]) --free;
            fixedCell[x,y] = true;
            dark[x,y] = ink;
        }

        private void Pattern(int x, int y, bool finder)
        {
            int radius = finder ? 4 : 2;
            for (int i = Math.Max(0,x-radius); i <= Math.Min(size-1,x+radius); i++)
                for (int j = Math.Max(0,y-radius); j <= Math.Min(size-1,y+radius); j++)
                {
                    int d = Math.Max(Math.Abs(i-x),Math.Abs(j-y));
                    Mark(i,j,finder ? (d == 3 || d <= 1) : d != 1);
                }
        }

        private static int Bch(int data, int length, int poly)
        {
            int r = data << length;
            for (int i = 5; i >= 0; --i)
                if ((r & (1 << (length+i))) != 0) r ^= poly << i;
            return (data << length) | r;
        }

        private void Format(int mask)
        {
            int word = Bch(mask,10,0x537) ^ 0x5412;
            for (int i = 0; i < 15; i++)
            {
                bool ink = ((word >> i) & 1) != 0;
                if (i <= 7) Mark(8,i < 6 ? i : i+1,ink);
                else Mark(i == 8 ? 7 : 14-i,8,ink);
                if (i < 8) Mark(size-1-i,8,ink);
                else Mark(8,size-15+i,ink);
            }
            Mark(8,size-8,true);
        }

        private static void Put(byte[] data, ref int index, int bits, int count)
        {
            while (count-- > 0)
            {
                if (((bits >> count) & 1) != 0) data[index/8] |= (byte)(128 >> (index%8));
                ++index;
            }
        }

        private static int Mul(int a, int b)
        {
            int r = 0;
            while (b != 0)
            {
                if ((b & 1) != 0) r ^= a;
                b >>= 1;
                a <<= 1;
                if (a >= 256) a ^= 0x11D;
            }
            return r;
        }

        private byte[] Interleave(byte[] data)
        {
            int count = Blocks[version], parity = Ecc[version];
            int[] generator = new int[parity+1];
            generator[0] = 1;
            int root = 1;
            for (int k = 1; k <= parity; k++)
            {
                for (int j = k; j > 0; --j)
                    generator[j] ^= Mul(generator[j-1],root);
                root = Mul(root,2);
            }
            int shortLength = data.Length / count, shorts = count - data.Length%count;
            byte[] result = new byte[data.Length+count*parity];
            byte[] check = new byte[parity];
            int cursor = 0;
            try
            {
                for (int b = 0; b < count; ++b)
                {
                    Array.Clear(check,0,parity);
                    int length = shortLength + (b < shorts ? 0 : 1);
                    for (int j = 0; j < length; j++)
                    {
                        byte input = data[cursor++];
                        result[j*count+b-(j == shortLength ? shorts : 0)] = input;
                        int factor = input ^ check[0];
                        for (int k = 0; k < parity; k++)
                            check[k] = (byte)(((k+1 < parity) ? check[k+1] : 0) ^ Mul(factor,generator[k+1]));
                    }
                    for (int k = 0; k < parity; k++) result[data.Length+k*count+b] = check[k];
                }
                return result;
            }
            finally { Array.Clear(check,0,check.Length); }
        }

        private static bool Flip(int mask, int x, int y)
        {
            switch (mask)
            {
                case 0: return (x+y)%2 == 0;
                case 1: return y%2 == 0;
                case 2: return x%3 == 0;
                case 3: return (x+y)%3 == 0;
                case 4: return (y/2+x/3)%2 == 0;
                case 5: return (x*y)%2+(x*y)%3 == 0;
                case 6: return ((x*y)%2+(x*y)%3)%2 == 0;
                default: return ((x*y)%3+(x+y)%2)%2 == 0;
            }
        }

        private void Draw(byte[] data, int mask)
        {
            Format(mask);
            int k = 0;
            bool up = true;
            for (int right = size-1; right > 0; right -= 2)
            {
                if (right == 6) --right;
                for (int i = 0; i < size; i++)
                {
                    int y = up ? size-1-i : i;
                    for (int x = right; x >= right-1; x--)
                    {
                        if (fixedCell[x,y]) continue;
                        bool bit = k < data.Length*8 && (data[k/8] & (128 >> (k%8))) != 0;
                        dark[x,y] = bit ^ Flip(mask,x,y);
                        ++k;
                    }
                }
                up = !up;
            }
        }

        private int Penalty()
        {
            int total = 0, ink = 0;
            for (int y = 0; y < size; ++y)
                for (int x = 0; x < size; ++x)
                {
                    bool b = dark[x,y];
                    if (b) ++ink;
                    if (x > 0 && y > 0 && dark[x-1,y] == b &&
                        dark[x,y-1] == b && dark[x-1,y-1] == b) total += 3;
                }
            for (int dir = 0; dir < 2; ++dir)
                for (int line = 0; line < size; ++line)
                {
                    int run = 0, window = 0;
                    bool last = false;
                    for (int i = 0; i < size; ++i)
                    {
                        bool b = dir == 0 ? dark[line,i] : dark[i,line];
                        run = b == last ? run+1 : 1;
                        last = b;
                        if (run >= 5) total += run == 5 ? 3 : 1;
                        window = ((window << 1) | (b ? 1 : 0)) & 2047;
                        if (i >= 10 && (window == 0x05D || window == 0x5D0)) total += 40;
                    }
                }
            return total + 10*(Math.Abs(20*ink-10*size*size)/(size*size));
        }

        internal static bool[,] Encode(byte[] uri)
        {
            if (uri == null || uri.Length == 0 || uri.Length > MaxBytes) return null;
            for (int v = 1; v <= 40; ++v)
            {
                QrSymbol qr = new QrSymbol(v);
                int capacity = qr.free/8 - Blocks[v]*Ecc[v];
                int lengthBits = v < 10 ? 8 : 16;
                if (uri.Length + lengthBits/8 + 1 > capacity) continue;
                byte[] data = new byte[capacity], words = null;
                try
                {
                    int idx = 0;
                    Put(data,ref idx,4,4);
                    Put(data,ref idx,uri.Length,lengthBits);
                    foreach (byte value in uri) Put(data,ref idx,value,8);
                    Put(data,ref idx,0,4);
                    for (int i = idx/8; i < capacity; ++i)
                        data[i] = (byte)((i-idx/8)%2 == 0 ? 236 : 17);
                    words = qr.Interleave(data);
                    int best = 0, score = int.MaxValue;
                    for (int mask = 0; mask < 8; mask++)
                    {
                        qr.Draw(words,mask);
                        int current = qr.Penalty();
                        if (current < score) { best = mask; score = current; }
                    }
                    qr.Draw(words,best);
                    return qr.dark;
                }
                finally
                {
                    Array.Clear(data,0,data.Length);
                    if (words != null) Array.Clear(words,0,words.Length);
                }
            }
            return null;
        }

        // Use whole pixels and leave a quiet zone at least four modules wide.
        internal static void Paint(Graphics g, Rectangle area, bool[,] map)
        {
            g.FillRectangle(Brushes.White,area);
            int n = map.GetLength(0);
            int scale = Math.Min(area.Width,area.Height)/(n+8);
            if (scale < 1) return;
            int left = area.Left+(area.Width-n*scale)/2;
            int top = area.Top+(area.Height-n*scale)/2;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (map[x,y]) g.FillRectangle(Brushes.Black,left+scale*x,top+scale*y,scale,scale);
        }
    }
}
