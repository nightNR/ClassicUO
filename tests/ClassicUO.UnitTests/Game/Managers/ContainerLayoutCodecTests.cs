// SPDX-License-Identifier: BSD-2-Clause
using System;
using System.Collections.Generic;
using ClassicUO.PluginAbi;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers
{
    public class ContainerLayoutCodecTests
    {
        private static ContainerLayoutSection Full() => new()
        {
            Serial = 0x40001234,
            Mode = ContainerLayoutMode.Blocks,
            StartX = -12,
            StartY = null,
            Direction = ContainerLayoutDirection.Left,
            WrapDirection = ContainerLayoutDirection.Up,
            Step = 17,
            Overflow = ContainerLayoutOverflow.Pile,
            WrapShift = 9,
            WrapIndent = -3,
            GroupGap = 11,
            LineLength = 90,
            Unplaced = ContainerLayoutUnplaced.Scatter,
            AllowOutside = true,
            Rules =
            {
                new ContainerLayoutRule
                {
                    Graphic = 0x0F7A,
                    Hue = 0,
                    Placement = ContainerLayoutPlacement.Absolute,
                    X = -40,
                    Y = 55,
                    PileLimit = 3,
                    MaxGroupLength = 70,
                    Direction = ContainerLayoutDirection.Down,
                    WrapDirection = ContainerLayoutDirection.Right,
                    Step = 0,
                    Overflow = ContainerLayoutOverflow.Wrap,
                    WrapShift = 4,
                    WrapIndent = 2,
                    GroupGap = -1,
                },
                new ContainerLayoutRule { Graphic = 0x0EED },
            },
        };

        private static bool Decodes(byte[] payload) => ContainerLayoutCodec.TryDecode(payload, out _);

        [Fact]
        public void Round_trip_keeps_every_field()
        {
            var sent = new List<ContainerLayoutSection> { Full(), new ContainerLayoutSection() };

            Assert.True(ContainerLayoutCodec.TryDecode(ContainerLayoutCodec.Encode(sent), out var received));

            Assert.Equivalent(sent, received, strict: true);
            Assert.Equal((ushort?)0, received[0].Rules[0].Hue);
            Assert.Null(received[0].Rules[1].Hue);
        }

        [Fact]
        public void Empty_set_is_version_and_zero_count()
        {
            byte[] payload = ContainerLayoutCodec.Encode(Array.Empty<ContainerLayoutSection>());

            Assert.Equal(new byte[] { ContainerLayoutCodec.Version, 0, 0, 0, 0 }, payload);
            Assert.True(ContainerLayoutCodec.TryDecode(payload, out var sections));
            Assert.Empty(sections);
        }

        [Fact]
        public void Rejects_unknown_version()
        {
            Assert.False(Decodes(new byte[] { 2, 0, 0, 0, 0 }));
        }

        [Fact]
        public void Rejects_every_truncation()
        {
            byte[] payload = ContainerLayoutCodec.Encode(new[] { Full() });

            for (int length = 0; length < payload.Length; length++)
            {
                Assert.False(Decodes(payload.AsSpan(0, length).ToArray()), "length " + length);
            }
        }

        [Fact]
        public void Rejects_trailing_bytes()
        {
            byte[] payload = ContainerLayoutCodec.Encode(new[] { Full() });
            Array.Resize(ref payload, payload.Length + 1);

            Assert.False(Decodes(payload));
        }

        [Fact]
        public void Rejects_out_of_range_enum()
        {
            byte[] payload = ContainerLayoutCodec.Encode(new[] { Full() });
            payload[9] = 7; // version(1) + count(4) + serial(4) -> mode

            Assert.False(Decodes(payload));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(ContainerLayoutCodec.MaxCount + 1)]
        public void Rejects_impossible_section_count(int count)
        {
            var payload = new byte[5];
            payload[0] = ContainerLayoutCodec.Version;
            BitConverter.GetBytes(count).CopyTo(payload, 1);

            Assert.False(Decodes(payload));
        }

        [Fact]
        public void Clamps_numbers_on_decode()
        {
            var section = new ContainerLayoutSection { Step = 2_000_000, StartX = -2_000_000 };

            Assert.True(ContainerLayoutCodec.TryDecode(ContainerLayoutCodec.Encode(new[] { section }), out var received));

            Assert.Equal(ContainerLayoutCodec.MaxMagnitude, received[0].Step);
            Assert.Equal(-ContainerLayoutCodec.MaxMagnitude, received[0].StartX);
        }

        [Fact]
        public void Invalid_section_cannot_be_encoded()
        {
            var section = new ContainerLayoutSection { Mode = (ContainerLayoutMode)9 };

            Assert.False(ContainerLayoutCodec.IsValid(section));
            Assert.False(ContainerLayoutCodec.IsValid(null));
            Assert.False(ContainerLayoutCodec.IsValid(new ContainerLayoutSection { Rules = null! }));
            Assert.Throws<ArgumentException>(() => ContainerLayoutCodec.Encode(new[] { section }));
        }
    }
}
