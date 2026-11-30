// SPDX-License-Identifier: BSD-2-Clause
using System;
using ClassicUO.Game.Managers;
using ClassicUO.PluginAbi;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers
{
    [CollectionDefinition("PluginContainerLayouts", DisableParallelization = true)]
    public class PluginContainerLayoutsCollection { }

    [Collection("PluginContainerLayouts")]
    public unsafe class PluginContainerLayoutsTests : IDisposable
    {
        private const uint Chest = 0x40000001, Other = 0x40000002;

        public void Dispose() => PluginContainerLayouts.Replace(Array.Empty<ContainerLayoutSection>());

        private static int Invoke(byte[] args)
        {
            var output = new byte[256];

            fixed (byte* a = args)
            fixed (byte* o = output)
            {
                return PluginGenericDispatch.Invoke(GenericOpcodes.SetContainerLayouts, (IntPtr)a, args.Length, (IntPtr)o, output.Length);
            }
        }

        private static int Set(params ContainerLayoutSection[] sections) => Invoke(ContainerLayoutCodec.Encode(sections));

        private static ContainerLayoutSection Section(uint serial, int step = 20) => new() { Serial = serial, Step = step };

        [Fact]
        public void Set_stores_the_sections()
        {
            Assert.Equal(0, Set(Section(Chest)));
            Assert.NotNull(PluginContainerLayouts.Find(Chest, 0));
        }

        [Fact]
        public void Set_replaces_the_previous_set()
        {
            Set(Section(Chest));
            Set(Section(Other));

            Assert.Null(PluginContainerLayouts.Find(Chest, 0));
            Assert.NotNull(PluginContainerLayouts.Find(Other, 0));
        }

        [Fact]
        public void Empty_set_clears()
        {
            Set(Section(Chest));

            Assert.Equal(0, Set());
            Assert.Null(PluginContainerLayouts.Find(Chest, 0));
        }

        [Theory]
        [InlineData(new byte[0])]
        [InlineData(new byte[] { 99, 0, 0, 0, 0 })]
        [InlineData(new byte[] { 1, 1, 0, 0, 0 })]
        public void Malformed_payload_keeps_the_previous_set(byte[] payload)
        {
            Set(Section(Chest));

            Assert.Equal(-2, Invoke(payload));
            Assert.NotNull(PluginContainerLayouts.Find(Chest, 0));
        }

        [Fact]
        public void Explicit_serial_beats_the_backpack_section()
        {
            Set(Section(0, step: 1), Section(Chest, step: 2));

            Assert.Equal(2, PluginContainerLayouts.Find(Chest, Chest).Step);
        }

        [Fact]
        public void Backpack_section_applies_only_to_the_backpack()
        {
            Set(Section(0));

            Assert.NotNull(PluginContainerLayouts.Find(Chest, Chest));
            Assert.Null(PluginContainerLayouts.Find(Other, Chest));
            Assert.Null(PluginContainerLayouts.Find(Chest, 0));
            Assert.Null(PluginContainerLayouts.Find(0, 0));
        }

        [Fact]
        public void First_section_in_pushed_order_wins()
        {
            Set(Section(Chest, step: 1), Section(Chest, step: 2));

            Assert.Equal(1, PluginContainerLayouts.Find(Chest, 0).Step);
        }

        [Fact]
        public void Opcode_is_listed_as_supported()
        {
            var output = new byte[256];
            int written;

            fixed (byte* o = output)
            {
                written = PluginGenericDispatch.Invoke(GenericOpcodes.GetSupportedOpcodes, IntPtr.Zero, 0, (IntPtr)o, output.Length);
            }

            bool listed = false;

            for (int i = 0; i < written / sizeof(int); i++)
            {
                listed |= BitConverter.ToInt32(output, i * sizeof(int)) == GenericOpcodes.SetContainerLayouts;
            }

            Assert.True(listed);
        }
    }
}
