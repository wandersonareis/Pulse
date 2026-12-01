using System;
using System.Collections.Generic;

namespace Pulse.Core
{
    public sealed class FFXIIIEncodingTest
    {
        public static void Test()
        {
            // Every supported codepage index must survive a trip through the game
            // bytes: index -> bytes -> index. Several byte pairs decode to the same
            // character (the font keeps the letters in more than one slot), so the
            // direction that must stay unique is bytes -> index.
            HashSet<int> indexes = new();
            foreach (int h in new[] {0x81, 0x85})
            {
                for (int l = 0; l < 256; l++)
                {
                    if (l == 0x80)
                        continue;

                    int index;
                    if (!FFXIIIEncodingMap.TryValueToIndex(h, l, out index))
                        continue;

                    if (!indexes.Add(index))
                        throw new NotImplementedException();

                    int hight, low;
                    FFXIIIEncodingMap.IndexToValue(index, out hight, out low);

                    if (h != hight || l != low)
                        throw new NotImplementedException();
                }
            }
        }
    }
}
