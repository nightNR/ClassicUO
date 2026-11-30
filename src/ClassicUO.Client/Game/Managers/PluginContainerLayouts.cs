// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.PluginAbi;

namespace ClassicUO.Game.Managers
{
    /// <summary>
    /// The container layouts last pushed by a plugin (<see cref="GenericOpcodes.SetContainerLayouts"/>).
    /// Kept in memory only and independent of the world, so the set survives logout until replaced.
    /// </summary>
    internal static unsafe class PluginContainerLayouts
    {
        private static IReadOnlyList<ContainerLayoutSection> _sections = Array.Empty<ContainerLayoutSection>();

        public static int Invoke(IntPtr argsPtr, int argsLen)
        {
            if (
                argsPtr == IntPtr.Zero
                || argsLen <= 0
                || !ContainerLayoutCodec.TryDecode(new ReadOnlySpan<byte>((void*)argsPtr, argsLen), out List<ContainerLayoutSection> sections)
            )
            {
                return -2; // malformed or unknown version: keep what we have
            }

            Replace(sections);

            foreach (Gump gump in UIManager.Gumps)
            {
                if (gump is ContainerGump container)
                {
                    container.RequestUpdateContents();
                }
            }

            return 0;
        }

        internal static void Replace(IReadOnlyList<ContainerLayoutSection> sections)
        {
            _sections = sections;
        }

        /// <summary>
        /// The section for a container: one naming its serial, otherwise a backpack section when it is the
        /// player's backpack. Within each kind the first pushed wins. Null when none applies.
        /// </summary>
        public static ContainerLayoutSection Find(uint containerSerial, uint backpackSerial)
        {
            IReadOnlyList<ContainerLayoutSection> sections = _sections;

            foreach (ContainerLayoutSection section in sections)
            {
                if (section.Serial != 0 && section.Serial == containerSerial)
                {
                    return section;
                }
            }

            if (backpackSerial == 0 || containerSerial != backpackSerial)
            {
                return null;
            }

            foreach (ContainerLayoutSection section in sections)
            {
                if (section.Serial == 0)
                {
                    return section;
                }
            }

            return null;
        }
    }
}
