// SPDX-License-Identifier: BSD-2-Clause
using ClassicUO.Game.UI.Controls;
using Xunit;

namespace ClassicUO.UnitTests.Game.UI
{
    public class ContainerLayoutHitTestTests
    {
        private sealed class Box : Control
        {
            public Box(int x, int y, int width, int height)
            {
                X = x;
                Y = y;
                Width = width;
                Height = height;
                AcceptMouseInput = true;
            }
        }

        // Owner covers (100,100)-(150,150); its child covers (160,110)-(180,130), outside it.
        private static (Control Owner, Control Child) Tree()
        {
            var owner = new Box(100, 100, 50, 50);
            var child = owner.Add(new Box(60, 10, 20, 20));

            return (owner, child);
        }

        private static Control Outside(Control owner, int x, int y, bool include = true)
        {
            Control result = null;
            ContainerLayoutHitTest.Outside(owner, x, y, ref result, _ => include);

            return result;
        }

        [Fact]
        public void Base_hit_test_misses_a_child_outside_the_owner()
        {
            var (owner, _) = Tree();
            Control result = null;

            owner.HitTest(165, 115, ref result);

            Assert.Null(result);
        }

        [Fact]
        public void Finds_an_included_child_outside_the_owner()
        {
            var (owner, child) = Tree();

            Assert.Same(child, Outside(owner, 165, 115));
        }

        [Fact]
        public void Empty_space_outside_stays_empty()
        {
            var (owner, _) = Tree();

            Assert.Null(Outside(owner, 200, 200));
        }

        [Fact]
        public void Skips_excluded_children()
        {
            var (owner, _) = Tree();

            Assert.Null(Outside(owner, 165, 115, include: false));
        }

        [Fact]
        public void Does_nothing_inside_the_owner()
        {
            var owner = new Box(100, 100, 50, 50);
            owner.Add(new Box(10, 10, 20, 20));

            Assert.Null(Outside(owner, 115, 115));
        }

        [Fact]
        public void Does_nothing_for_a_hidden_owner()
        {
            var (owner, _) = Tree();
            owner.IsVisible = false;

            Assert.Null(Outside(owner, 165, 115));
        }
    }
}
