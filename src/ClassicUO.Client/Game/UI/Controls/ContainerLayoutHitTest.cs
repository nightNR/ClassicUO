// SPDX-License-Identifier: BSD-2-Clause

using System;

namespace ClassicUO.Game.UI.Controls
{
    internal static class ContainerLayoutHitTest
    {
        /// <summary>
        /// Tests the children accepted by <paramref name="include"/> for a point outside
        /// <paramref name="owner"/>'s rectangle, which <see cref="Control.HitTest(int, int, ref Control)"/>
        /// never descends into.
        /// </summary>
        public static void Outside(Control owner, int x, int y, ref Control res, Predicate<Control> include)
        {
            if (!owner.IsVisible || !owner.IsEnabled || owner.IsDisposed)
            {
                return;
            }

            if (owner.Bounds.Contains(x - owner.ParentX - owner.Offset.X, y - owner.ParentY - owner.Offset.Y))
            {
                return;
            }

            for (int i = 0; i < owner.Children.Count; ++i)
            {
                Control child = owner.Children[i];

                if ((child.Page == 0 || child.Page == owner.ActivePage) && include(child))
                {
                    child.HitTest(x, y, ref res);
                }
            }
        }
    }
}
