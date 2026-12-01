using System.Text;
using Pulse.Core;
using Xunit;

namespace Pulse.Tests
{
    /// <summary>
    /// Codepage of the latin extended page (game lead byte 0x85) of the US games.
    /// </summary>
    /// <remarks>
    /// Every entry is the canonical pair of bytes (0x85:9F..DE) that the game
    /// renders, verified in game and matching the ff13 resources app.
    /// The compact block (0x85:81..9D) was a legacy alias that the game does
    /// not render; it is neither decoded nor written anymore.
    /// The accented letters are plain characters in both directions, the encoding
    /// does not use tags for them.
    /// </remarks>
    public sealed class FFXIIITextEncodingTests
    {
        private static FFXIIITextEncoding Encoding => FFXIIITextEncodingFactory.DefaultEuroEncoding.Value;

        private const byte LatinPage = 0x85;

        /// <summary>
        /// Latin extended page: character, high byte, low byte.
        /// </summary>
        public static readonly TheoryData<char, byte, byte> LatinExtendedCharacters = new()
        {
            // Symbols
            {'€', LatinPage, 0x40},
            {'‚', LatinPage, 0x42},
            {'„', LatinPage, 0x44},
            {'…', LatinPage, 0x45},
            {'†', LatinPage, 0x46},
            {'‡', LatinPage, 0x47},
            {'‰', LatinPage, 0x49},
            {'Š', LatinPage, 0x4A},
            {'‹', LatinPage, 0x4B},
            {'Œ', LatinPage, 0x4C},
            {'Ž', LatinPage, 0x4E},
            {'‘', LatinPage, 0x51},
            {'’', LatinPage, 0x52},
            {'“', LatinPage, 0x53},
            {'”', LatinPage, 0x54},
            {'•', LatinPage, 0x55},
            {'–', LatinPage, 0x56},
            {'—', LatinPage, 0x57},
            {'™', LatinPage, 0x59},
            {'š', LatinPage, 0x5A},
            {'›', LatinPage, 0x5B},
            {'œ', LatinPage, 0x5C},
            {'ž', LatinPage, 0x5E},
            {'Ÿ', LatinPage, 0x5F},
            {'¡', LatinPage, 0x61},
            {'¢', LatinPage, 0x62},
            {'£', LatinPage, 0x63},
            {'¤', LatinPage, 0x64},
            {'¥', LatinPage, 0x65},
            {'¦', LatinPage, 0x66},
            {'§', LatinPage, 0x67},
            {'¨', LatinPage, 0x68},
            {'©', LatinPage, 0x69},
            {'ª', LatinPage, 0x6A},
            {'«', LatinPage, 0x6B},
            {'¬', LatinPage, 0x6C},
            {'®', LatinPage, 0x6E},
            {'°', LatinPage, 0x70},
            {'±', LatinPage, 0x71},
            {'²', LatinPage, 0x72},
            {'³', LatinPage, 0x73},
            {'´', LatinPage, 0x74},
            {'µ', LatinPage, 0x75},
            {'¶', LatinPage, 0x76},
            {'·', LatinPage, 0x77},
            {'¸', LatinPage, 0x78},
            {'¹', LatinPage, 0x79},
            {'º', LatinPage, 0x7A},
            {'»', LatinPage, 0x7B},
            {'¼', LatinPage, 0x7C},
            {'½', LatinPage, 0x7D},
            {'¾', LatinPage, 0x7E},
            {'¿', LatinPage, 0x80},

            // Accented letters — CANONICAL block 0x85:9F..DE = U+00C0..U+00FF.
            // These are the bytes the game renders (verified in game, and the
            // same table the ff13 resources app uses).
            {'À', LatinPage, 0x9F},
            {'Á', LatinPage, 0xA0},
            {'Â', LatinPage, 0xA1},
            {'Ã', LatinPage, 0xA2},
            {'Ä', LatinPage, 0xA3},
            {'Å', LatinPage, 0xA4},
            {'Æ', LatinPage, 0xA5},
            {'Ç', LatinPage, 0xA6},
            {'È', LatinPage, 0xA7},
            {'É', LatinPage, 0xA8},
            {'Ê', LatinPage, 0xA9},
            {'Ë', LatinPage, 0xAA},
            {'Ì', LatinPage, 0xAB},
            {'Í', LatinPage, 0xAC},
            {'Î', LatinPage, 0xAD},
            {'Ï', LatinPage, 0xAE},
            {'Ð', LatinPage, 0xAF},
            {'Ñ', LatinPage, 0xB0},
            {'Ò', LatinPage, 0xB1},
            {'Ó', LatinPage, 0xB2},
            {'Ô', LatinPage, 0xB3},
            {'Õ', LatinPage, 0xB4},
            {'Ö', LatinPage, 0xB5},
            {'×', LatinPage, 0xB6},
            {'Ø', LatinPage, 0xB7},
            {'Ù', LatinPage, 0xB8},
            {'Ú', LatinPage, 0xB9},
            {'Û', LatinPage, 0xBA},
            {'Ü', LatinPage, 0xBB},
            {'Ý', LatinPage, 0xBC},
            {'Þ', LatinPage, 0xBD},
            {'ß', LatinPage, 0xBE},
            {'à', LatinPage, 0xBF},
            {'á', LatinPage, 0xC0},
            {'â', LatinPage, 0xC1},
            {'ã', LatinPage, 0xC2},
            {'ä', LatinPage, 0xC3},
            {'å', LatinPage, 0xC4},
            {'æ', LatinPage, 0xC5},
            {'ç', LatinPage, 0xC6},
            {'è', LatinPage, 0xC7},
            {'é', LatinPage, 0xC8},
            {'ê', LatinPage, 0xC9},
            {'ë', LatinPage, 0xCA},
            {'ì', LatinPage, 0xCB},
            {'í', LatinPage, 0xCC},
            {'î', LatinPage, 0xCD},
            {'ï', LatinPage, 0xCE},
            {'ð', LatinPage, 0xCF},
            {'ñ', LatinPage, 0xD0},
            {'ò', LatinPage, 0xD1},
            {'ó', LatinPage, 0xD2},
            {'ô', LatinPage, 0xD3},
            {'õ', LatinPage, 0xD4},
            {'ö', LatinPage, 0xD5},
            {'÷', LatinPage, 0xD6},
            {'ø', LatinPage, 0xD7},
            {'ù', LatinPage, 0xD8},
            {'ú', LatinPage, 0xD9},
            {'û', LatinPage, 0xDA},
            {'ü', LatinPage, 0xDB},
            {'ý', LatinPage, 0xDC},
            {'þ', LatinPage, 0xDD},
            {'ÿ', LatinPage, 0xDE}
        };

        [Theory]
        [MemberData(nameof(LatinExtendedCharacters))]
        public void Encode_Character_ProducesGameBytes(char character, byte hight, byte low)
        {
            byte[] bytes = Encoding.GetBytes(character.ToString());

            Assert.Equal(new[] { hight, low }, bytes);
            Assert.Equal(2, Encoding.GetByteCount(character.ToString().ToCharArray(), 0, 1));
        }

        [Theory]
        [MemberData(nameof(LatinExtendedCharacters))]
        public void Decode_GameBytes_ProducesCharacter(char character, byte hight, byte low)
        {
            string text = Encoding.GetString(new[] { hight, low });

            Assert.Equal(character.ToString(), text);
            Assert.Equal(1, Encoding.GetCharCount(new[] { hight, low }));
        }

        [Theory]
        [MemberData(nameof(LatinExtendedCharacters))]
        public void RoundTrip_Character_SurvivesBothDirections(char character, byte hight, byte low)
        {
            byte[] bytes = Encoding.GetBytes(character.ToString());

            Assert.Equal(new[] { hight, low }, bytes);
            Assert.Equal(character.ToString(), Encoding.GetString(bytes));
            Assert.Equal(bytes, Encoding.GetBytes(Encoding.GetString(bytes)));
        }

        [Theory]
        [InlineData((byte)0x7F)] // old ¿ alias
        [InlineData((byte)0x81)] // compact Á
        [InlineData((byte)0x89)] // compact É
        [InlineData((byte)0x9D)] // compact Ý
        public void Decode_RemovedLegacySlot_FallsBackToPlaceholder(byte low)
        {
            // The compact block is not part of the game anymore; decoding it
            // yields the same placeholder as any other unused slot.
            Assert.Equal("?", Encoding.GetString(new[] { LatinPage, low }));
        }

        [Fact]
        public void Encode_LatinSupplement_NeverWritesTheLegacyCompactBlock()
        {
            for (char character = '\u00C0'; character <= '\u00FF'; character++)
            {
                byte[] bytes = Encoding.GetBytes(character.ToString());

                Assert.Equal(2, bytes.Length);
                Assert.Equal(LatinPage, bytes[0]);
                Assert.InRange(bytes[1], (byte)0x9F, (byte)0xDE);
            }
        }

        [Fact]
        public void Decode_AccentBytes_ProducesTheLetterNotATag()
        {
            string text = Encoding.GetString(new byte[] { LatinPage, 0xA8 });

            Assert.Equal("É", text);
            Assert.DoesNotContain("{", text);
        }

        [Fact]
        public void Encode_AccentedWord_ProducesLetterBytes()
        {
            byte[] bytes = Encoding.GetBytes("Épico");

            Assert.Equal(new byte[] { LatinPage, 0xA8, (byte)'p', (byte)'i', (byte)'c', (byte)'o' }, bytes);
        }

        [Fact]
        public void Decode_UnusedLatinSlot_FallsBackToPlaceholder()
        {
            // The slot 0x9E is not used by the font, the pair is not dropped.
            Assert.Equal("?", Encoding.GetString(new byte[] { LatinPage, 0x9E }));
        }

        [Fact]
        public void RoundTrip_ValueWithAccentsLettersAndTags_IsPreserved()
        {
            string value = "Missão Completa{Text NewLine}Preço: 100{End}{Icon FilledCirlces}";

            Assert.Equal(value, Encoding.GetString(Encoding.GetBytes(value)));
        }

        [Fact]
        public void GetByteCount_OfMixedValue_MatchesTheWrittenCount()
        {
            string value = "Voçê pode obter Conteúdo {VarF7 64} {Color Gold}Açaí{Color White}";
            char[] chars = value.ToCharArray();

            int count = Encoding.GetByteCount(chars, 0, chars.Length);
            byte[] bytes = new byte[count];
            Encoding.GetBytes(chars, 0, chars.Length, bytes, 0);

            Assert.Equal(value, Encoding.GetString(bytes));
            Assert.Equal(count, bytes.Length);
        }

        [Fact]
        public void Encode_AsciiCharacters_KeepsTheSingleByte()
        {
            byte[] bytes = Encoding.GetBytes("ABC abc 123 !?");

            Assert.Equal(System.Text.Encoding.ASCII.GetBytes("ABC abc 123 !?"), bytes);
        }

        [Fact]
        public void Encode_UnknownCharacter_FallsBackToTheCodepageDefault()
        {
            // A character that is absent from the codepage never throws.
            byte[] bytes = Encoding.GetBytes("漢");

            Assert.Single(bytes);
        }

        [Theory]
        [InlineData("{VarF2 OliveDark}")]
        [InlineData("{VarF2 CyanDark}")]
        [InlineData("{VarF2 PurpleDark}")]
        [InlineData("{VarF2 GrayDark}")]
        [InlineData("{VarF2 90}")]
        public void RoundTrip_VarF2Tag_IsByteExact(string tag)
        {
            // The game uses the 0xF2 lead byte with a color like parameter.
            Assert.Equal(tag, Encoding.GetString(Encoding.GetBytes(tag)));
        }

        [Fact]
        public void Decode_VarF2Bytes_ProducesTheNamedTag()
        {
            string text = Encoding.GetString(new byte[] { 0xF2, 0x52 });

            Assert.Equal("{VarF2 OliveDark}", text);
        }
    }
}
