// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.PluginAbi;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Xml;

namespace ClassicUO.Game.UI.Gumps
{
    internal class ContainerGump : TextContainerGump
    {
        private long _corpseEyeTicks;
        private long _nextPathSync;
        private ContainerData _data;
        private int _eyeCorspeOffset;
        private GumpPic _eyeGumpPic;
        private GumpPicContainer _gumpPicContainer;
        private readonly bool _hideIfEmpty;
        private HitBox _hitBox;
        private bool _isMinimized;
        private GridContainerView _gridView;
        private int _gridPage;
        private int _gridScroll;
        private Button _gridResizeButton;
        private bool _gridResizeClicked;
        private Point _gridResizeStart;
        private bool _layoutAllowsOutside;

        private const int GRID_MIN_WIDTH = 72;
        private const int GRID_MIN_HEIGHT = 58;

        internal const int CORPSES_GUMP = 0x0009;

        // Top strip reserved in grid Toggle mode so the corner toggle button does not
        // overlap the first row of grid cells.
        private const int TOGGLE_HEADER_HEIGHT = 24;

        public ContainerGump(World world) : base(world, 0, 0) { }

        public ContainerGump(World world, uint serial, ushort gumpid, bool playsound) : base(world, serial, 0)
        {
            Item item = world.Items.Get(serial);

            if (item == null)
            {
                Dispose();

                return;
            }

            Graphic = gumpid;

            // New Backpack gumps. Client Version 7.0.53.1
            if (
                item == world.Player.FindItemByLayer(Layer.Backpack)
                && Client.Game.UO.Version >= ClassicUO.Utility.ClientVersion.CV_705301
                && ProfileManager.CurrentProfile != null
            )
            {
                var gumps = Client.Game.UO.Gumps;

                switch (ProfileManager.CurrentProfile.BackpackStyle)
                {
                    case 1:
                        if (gumps.GetGump(0x775E).Texture != null)
                        {
                            Graphic = 0x775E; // Suede Backpack
                        }

                        break;
                    case 2:
                        if (gumps.GetGump(0x7760).Texture != null)
                        {
                            Graphic = 0x7760; // Polar Bear Backpack
                        }

                        break;
                    case 3:
                        if (gumps.GetGump(0x7762).Texture != null)
                        {
                            Graphic = 0x7762; // Ghoul Skin Backpack
                        }

                        break;
                    default:
                        if (gumps.GetGump(0x003C).Texture != null)
                        {
                            Graphic = 0x003C; // Default Backpack
                        }

                        break;
                }
            }

            BuildGump();

            if (Graphic == CORPSES_GUMP)
            {
                if (world.Player.ManualOpenedCorpses.Contains(LocalSerial))
                {
                    world.Player.ManualOpenedCorpses.Remove(LocalSerial);
                }
                else if (
                    world.Player.AutoOpenedCorpses.Contains(LocalSerial)
                    && ProfileManager.CurrentProfile != null
                    && ProfileManager.CurrentProfile.SkipEmptyCorpse
                )
                {
                    IsVisible = false;
                    _hideIfEmpty = true;
                }
            }

            if (_data.OpenSound != 0 && playsound)
            {
                Client.Game.Audio.PlaySound(_data.OpenSound);
            }
        }

        public ushort Graphic { get; }

        public override GumpType GumpType => GumpType.Container;

        public bool IsMinimized
        {
            get => _isMinimized;
            set
            {
                if (_gumpPicContainer == null)
                {
                    // Grid mode: no iconized artwork, minimize is disabled.
                    _isMinimized = false;
                    return;
                }

                //if (_isMinimized != value)
                {
                    _isMinimized = value;
                    _gumpPicContainer.Graphic = value ? _data.IconizedGraphic : Graphic;
                    float scale = GetScale();

                    Width = _gumpPicContainer.Width = (int)(_gumpPicContainer.Width * scale);
                    Height = _gumpPicContainer.Height = (int)(_gumpPicContainer.Height * scale);

                    foreach (Control c in Children)
                    {
                        c.IsVisible = !value;
                    }

                    _gumpPicContainer.IsVisible = true;

                    SetInScreen();
                }
            }
        }

        public bool IsChessboard =>
            Graphic == 0x091A;

        public bool IsBackgammonBoard =>
            Graphic == 0x092E;

        private static bool ResolveGridView(uint serial)
        {
            var profile = ProfileManager.CurrentProfile;

            if (profile == null)
            {
                return false;
            }

            return ContainerViewModeResolver.Resolve(
                profile.ContainerViewMode,
                profile.ContainerToggleDefaultGrid,
                profile.ContainerGridStates,
                serial
            );
        }

        private void BuildGump()
        {
            CanMove = true;
            CanCloseWithRightClick = true;
            WantUpdateSize = false;

            Item item = World.Items.Get(LocalSerial);

            if (item == null)
            {
                Dispose();

                return;
            }

            _data = World.ContainerManager.Get(Graphic);

            _gridView = null;

            if (ResolveGridView(LocalSerial))
            {
                BuildGridBranch();
            }
            else
            {
                BuildStandardBranch(item);
            }

            AddToggleButtonIfNeeded();
            AddPinButton();
        }

        private void BuildStandardBranch(Item item)
        {
            float scale = GetScale();
            ushort g = _data.Graphic;

            _gumpPicContainer?.Dispose();
            _hitBox?.Dispose();

            _hitBox = new HitBox(
                (int)(_data.MinimizerArea.X * scale),
                (int)(_data.MinimizerArea.Y * scale),
                (int)(_data.MinimizerArea.Width * scale),
                (int)(_data.MinimizerArea.Height * scale)
            );

            _hitBox.MouseUp += HitBoxOnMouseUp;
            Add(_hitBox);

            Add(_gumpPicContainer = new GumpPicContainer(0, 0, g, 0));
            _gumpPicContainer.MouseDoubleClick += GumpPicContainerOnMouseDoubleClick;

            if (Graphic == CORPSES_GUMP)
            {
                _eyeGumpPic?.Dispose();
                Add(_eyeGumpPic = new GumpPic((int)(45 * scale), (int)(30 * scale), 0x0045, 0));

                _eyeGumpPic.Width = (int)(_eyeGumpPic.Width * scale);
                _eyeGumpPic.Height = (int)(_eyeGumpPic.Height * scale);
            }
            else if (ProfileManager.CurrentProfile.HueContainerGumps)
            {
                _gumpPicContainer.Hue = item.Hue;
            }

            Width = _gumpPicContainer.Width = (int)(_gumpPicContainer.Width * scale);
            Height = _gumpPicContainer.Height = (int)(_gumpPicContainer.Height * scale);
        }

        private void BuildGridBranch()
        {
            // Grid mode has no minimizer hitbox, no container art, and no corpse eye.
            _gumpPicContainer = null;
            _hitBox = null;
            _eyeGumpPic = null;

            // In Toggle mode reserve a top strip so the corner toggle button sits above
            // the grid instead of over the top-right cell.
            int headerHeight =
                ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.ContainerViewMode == 2
                    ? TOGGLE_HEADER_HEIGHT
                    : 0;

            var profile = ProfileManager.CurrentProfile;
            bool usePagination = profile?.GridContainerUsePagination == true;
            int gridWidth = GridContainerLayout.GridWidth();
            int gridHeight = GridContainerLayout.GridHeight();

            if (!usePagination && _gridResizeClicked)
            {
                // The gump was rebuilt (e.g. a container update) while the resize anchor is held:
                // keep the size being dragged instead of falling back to the last saved one.
                Point drag = Mouse.LDragOffset;
                gridWidth = Math.Max(GRID_MIN_WIDTH, _gridResizeStart.X + drag.X);
                gridHeight = Math.Max(GRID_MIN_HEIGHT, _gridResizeStart.Y + drag.Y - headerHeight);
            }
            else if (!usePagination
                && profile?.GridContainerSizes != null
                && profile.GridContainerSizes.TryGetValue(LocalSerial, out GridContainerSize savedSize))
            {
                gridWidth = Math.Max(GRID_MIN_WIDTH, savedSize.Width);
                gridHeight = Math.Max(GRID_MIN_HEIGHT, savedSize.Height);
            }

            _gridView = new GridContainerView(this, usePagination, gridWidth, gridHeight)
            {
                X = 0,
                Y = headerHeight
            };
            Add(_gridView);
            _gridView.Rebuild();
            _gridView.SetPage(_gridPage);
            _gridView.SetScrollValue(_gridScroll);

            Width = _gridView.Width;
            Height = _gridView.Height + headerHeight;

            if (!usePagination)
            {
                _gridResizeButton = new Button(0, 0x837, 0x838, 0x838)
                {
                    X = Width,
                    Y = Height
                };
                _gridResizeButton.X = Width - _gridResizeButton.Width + 2;
                _gridResizeButton.Y = Height - _gridResizeButton.Height + 2;
                _gridResizeButton.MouseDown += GridResizeButtonOnMouseDown;
                _gridResizeButton.MouseUp += GridResizeButtonOnMouseUp;
                Add(_gridResizeButton);
            }
        }

        private void GridResizeButtonOnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtonType.Left)
            {
                _gridResizeClicked = true;
                _gridResizeStart = new Point(Width, Height);
            }
        }

        private void GridResizeButtonOnMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtonType.Left)
            {
                _gridResizeClicked = false;
                SaveGridSize();
            }
        }

        private void SaveGridSize()
        {
            var profile = ProfileManager.CurrentProfile;

            if (profile == null || _gridView == null || profile.GridContainerUsePagination)
            {
                return;
            }

            profile.GridContainerSizes ??= new();
            profile.GridContainerSizes[LocalSerial] = new GridContainerSize(_gridView.Width, _gridView.Height);
            profile.Save(World, ProfileManager.ProfilePath);
        }

        private void AddToggleButtonIfNeeded()
        {
            if (ProfileManager.CurrentProfile == null
                || ProfileManager.CurrentProfile.ContainerViewMode != 2)
            {
                return;
            }

            NiceButton btn = new NiceButton(
                Width - 22,
                2,
                20,
                20,
                ButtonAction.Activate,
                _gridView != null ? "S" : "G"
            )
            {
                IsSelectable = false
            };

            btn.MouseUp += ToggleButtonOnMouseUp;

            Add(btn);
        }

        private void AddPinButton()
        {
            bool hasGridToggle =
                ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.ContainerViewMode == 2;

            bool pinned = World.ContainerManager.IsPinned(LocalSerial);

            NiceButton btn = new NiceButton(
                hasGridToggle ? Width - 44 : Width - 22,
                2,
                20,
                20,
                ButtonAction.Activate,
                "P",
                0,
                TEXT_ALIGN_TYPE.TS_CENTER,
                pinned ? (ushort)0x0044 : (ushort)0xFFFF
            )
            {
                IsSelectable = false
            };

            btn.SetTooltip(
                pinned
                    ? "Container is protected from auto-close — click to unpin"
                    : "Keep this container open — click to pin"
            );

            btn.MouseUp += PinButtonOnMouseUp;

            Add(btn);
        }

        private void PinButtonOnMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtonType.Left)
            {
                return;
            }

            bool pinned = World.ContainerManager.IsPinned(LocalSerial);
            World.ContainerManager.SetPinned(LocalSerial, !pinned);

            RequestUpdateContents();
        }

        private void ToggleButtonOnMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtonType.Left)
            {
                return;
            }

            var profile = ProfileManager.CurrentProfile;

            if (profile == null)
            {
                return;
            }

            profile.ContainerGridStates[LocalSerial] = ContainerViewModeResolver.ComputeToggleValue(
                profile.ContainerToggleDefaultGrid,
                profile.ContainerGridStates,
                LocalSerial
            );

            RequestUpdateContents();
        }

        // Container gumps are client-side and carry no server-gump buttons. The grid
        // paginator (Prev/Next) and the view-mode toggle are NiceButtons using
        // ButtonAction.Activate, whose click routes here through Gump.OnButtonClick —
        // which treats any button on a LocalSerial gump as a server gump reply and
        // Dispose()s the window. Those buttons do their real work in their own MouseUp
        // handlers, so swallow the routed click here to keep the container open.
        // Right-click close is unaffected (it disposes via Control.CloseWithRightClick).
        public override void OnButtonClick(int buttonID)
        {
        }

        private void HitBoxOnMouseUp(object sender, MouseEventArgs e)
        {
            if (
                e.Button == MouseButtonType.Left
                && !IsMinimized
                && !Client.Game.UO.GameCursor.ItemHold.Enabled
            )
            {
                Point offset = Mouse.LDragOffset;

                if (
                    Math.Abs(offset.X) < Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS
                    && Math.Abs(offset.Y) < Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS
                )
                {
                    IsMinimized = true;
                }
            }
        }

        private void GumpPicContainerOnMouseDoubleClick(object sender, MouseDoubleClickEventArgs e)
        {
            if (e.Button == MouseButtonType.Left && IsMinimized)
            {
                IsMinimized = false;
                e.Result = true;
            }
        }

        protected override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            if (button != MouseButtonType.Left || UIManager.IsMouseOverWorld)
            {
                return;
            }

            Entity it = SelectedObject.Object as Entity;
            uint serial = it != null ? it.Serial : 0;
            uint dropcontainer = LocalSerial;

            if (
                World.TargetManager.IsTargeting
                && !Client.Game.UO.GameCursor.ItemHold.Enabled
                && SerialHelper.IsValid(serial)
            )
            {
                World.TargetManager.Target(serial);
                Mouse.CancelDoubleClick = true;

                if (World.TargetManager.TargetingState == CursorTarget.SetTargetClientSide)
                {
                    UIManager.Add(new InspectorGump(World, World.Get(serial)));
                }
            }
            else
            {
                Entity thisCont = World.Items.Get(dropcontainer);

                if (thisCont == null)
                {
                    return;
                }

                thisCont = World.Get(((Item)thisCont).RootContainer);

                if (thisCont == null)
                {
                    return;
                }

                bool candrop = thisCont.Distance <= Constants.DRAG_ITEMS_DISTANCE;

                if (candrop && SerialHelper.IsValid(serial))
                {
                    candrop = false;

                    if (
                        Client.Game.UO.GameCursor.ItemHold.Enabled
                        && !Client.Game.UO.GameCursor.ItemHold.IsFixedPosition
                    )
                    {
                        candrop = true;

                        Item target = World.Items.Get(serial);

                        if (target != null)
                        {
                            if (target.ItemData.IsContainer)
                            {
                                dropcontainer = target.Serial;
                                x = 0xFFFF;
                                y = 0xFFFF;
                            }
                            else if (
                                target.ItemData.IsStackable
                                && target.Graphic == Client.Game.UO.GameCursor.ItemHold.Graphic
                            )
                            {
                                dropcontainer = target.Serial;
                                x = target.X;
                                y = target.Y;
                            }
                            else
                            {
                                switch (target.Graphic)
                                {
                                    case 0x0EFA:
                                    case 0x2253:
                                    case 0x2252:
                                    case 0x238C:
                                    case 0x23A0:
                                    case 0x2D50:
                                    {
                                        dropcontainer = target.Serial;
                                        x = target.X;
                                        y = target.Y;

                                        break;
                                    }
                                }
                            }
                        }
                    }
                }

                if (
                    !candrop
                    && Client.Game.UO.GameCursor.ItemHold.Enabled
                    && !Client.Game.UO.GameCursor.ItemHold.IsFixedPosition
                )
                {
                    Client.Game.Audio.PlaySound(0x0051);
                }

                if (
                    candrop
                    && Client.Game.UO.GameCursor.ItemHold.Enabled
                    && !Client.Game.UO.GameCursor.ItemHold.IsFixedPosition
                )
                {
                    ContainerGump gump = UIManager.GetGump<ContainerGump>(dropcontainer);

                    if (
                        gump != null
                        && (
                            it == null
                            || it.Serial != dropcontainer
                                && it is Item item
                                && !item.ItemData.IsContainer
                        )
                    )
                    {
                        if (gump.IsChessboard)
                        {
                            y += 20;
                        }

                        Rectangle containerBounds = World.ContainerManager.Get(gump.Graphic).Bounds;

                        ref readonly var spriteInfo = ref (
                            (gump.IsChessboard || gump.IsBackgammonBoard)
                                ? ref Client.Game.UO.Gumps.GetGump(
                                    (ushort)(
                                        Client.Game.UO.GameCursor.ItemHold.DisplayedGraphic
                                        - Constants.ITEM_GUMP_TEXTURE_OFFSET
                                    )
                                )
                                : ref Client.Game.UO.Arts.GetArt(Client.Game.UO.GameCursor.ItemHold.DisplayedGraphic)
                        );

                        float scale = GetScale();

                        bool clampToBounds =
                            ProfileManager.CurrentProfile == null
                            || !ProfileManager.CurrentProfile.AllowItemsOutsideContainerBounds;

                        containerBounds.X = (int)(containerBounds.X * scale);
                        containerBounds.Y = (int)(containerBounds.Y * scale);
                        containerBounds.Width = (int)(containerBounds.Width * scale);
                        containerBounds.Height = (int)(
                            (containerBounds.Height + (gump.IsChessboard ? 20 : 0)) * scale
                        );

                        if (spriteInfo.Texture != null)
                        {
                            int textureW,
                                textureH;

                            if (
                                ProfileManager.CurrentProfile != null
                                && ProfileManager.CurrentProfile.ScaleItemsInsideContainers
                            )
                            {
                                textureW = (int)(spriteInfo.UV.Width * scale);
                                textureH = (int)(spriteInfo.UV.Height * scale);
                            }
                            else
                            {
                                textureW = spriteInfo.UV.Width;
                                textureH = spriteInfo.UV.Height;
                            }

                            if (
                                ProfileManager.CurrentProfile != null
                                && ProfileManager.CurrentProfile.RelativeDragAndDropItems
                            )
                            {
                                x += Client.Game.UO.GameCursor.ItemHold.MouseOffset.X;
                                y += Client.Game.UO.GameCursor.ItemHold.MouseOffset.Y;
                            }

                            x -= textureW >> 1;
                            y -= textureH >> 1;

                            if (clampToBounds)
                            {
                                if (x + textureW > containerBounds.Width)
                                {
                                    x = containerBounds.Width - textureW;
                                }

                                if (y + textureH > containerBounds.Height)
                                {
                                    y = containerBounds.Height - textureH;
                                }
                            }
                        }

                        if (clampToBounds)
                        {
                            if (x < containerBounds.X)
                            {
                                x = containerBounds.X;
                            }

                            if (y < containerBounds.Y)
                            {
                                y = containerBounds.Y;
                            }
                        }

                        x = (int)(x / scale);
                        y = (int)(y / scale);
                    }

                    GameActions.DropItem(
                        Client.Game.UO.GameCursor.ItemHold.Serial,
                        x,
                        y,
                        0,
                        dropcontainer
                    );

                    Mouse.CancelDoubleClick = true;
                }
                else if (!Client.Game.UO.GameCursor.ItemHold.Enabled && SerialHelper.IsValid(serial))
                {
                    if (!World.DelayedObjectClickManager.IsEnabled)
                    {
                        Point off = Mouse.LDragOffset;

                        World.DelayedObjectClickManager.Set(
                            serial,
                            Mouse.Position.X - off.X - ScreenCoordinateX,
                            Mouse.Position.Y - off.Y - ScreenCoordinateY,
                            Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK
                        );
                    }
                }
            }
        }

        public override void Update()
        {
            if (_gridResizeClicked && !Mouse.LButtonPressed)
            {
                // The button that got the press can be destroyed by a rebuild before its MouseUp
                // arrives, which would leave the anchor glued to the cursor. The physical button
                // state is the authority: end the resize and persist the size here.
                _gridResizeClicked = false;
                SaveGridSize();
            }

            if (_gridResizeClicked && _gridView != null)
            {
                Point offset = Mouse.LDragOffset;
                int headerHeight = _gridView.Y;
                int width = Math.Max(GRID_MIN_WIDTH, _gridResizeStart.X + offset.X);
                int height = Math.Max(GRID_MIN_HEIGHT + headerHeight, _gridResizeStart.Y + offset.Y);

                if (Width != width || Height != height)
                {
                    Width = width;
                    Height = height;
                    _gridView.Resize(width, height - headerHeight);
                    _gridResizeButton.X = Width - _gridResizeButton.Width + 2;
                    _gridResizeButton.Y = Height - _gridResizeButton.Height + 2;
                }
            }

            base.Update();

            if (IsDisposed)
            {
                return;
            }

            Item item = World.Items.Get(LocalSerial);

            if (item == null || item.IsDestroyed)
            {
                if (World.ContainerManager.IsPinned(LocalSerial))
                {
                    // Backing item is gone (server destroy+recreate around events like death) —
                    // stay open with stale contents instead of self-closing; Update() naturally
                    // resumes once the server re-adds the same serial.
                    return;
                }

                Dispose();

                return;
            }

            if (
                _nextPathSync < Time.Ticks
                && World.Player != null
                && !World.Player.IsDead
                && World.ContainerManager.IsPinned(LocalSerial)
            )
            {
                // Keep the pinned container's path to the backpack current so it survives death.
                _nextPathSync = (long)Time.Ticks + 2000;
                World.ContainerManager.RememberPinnedChain(LocalSerial);
            }

            if (
                UIManager.MouseOverControl != null
                && UIManager.MouseOverControl.RootParent == this
                && ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.HighlightContainerWhenSelected
            )
            {
                SelectedObject.SelectedContainer = item;
            }

            if (Graphic == CORPSES_GUMP && _eyeGumpPic != null && _corpseEyeTicks < Time.Ticks)
            {
                _eyeCorspeOffset = _eyeCorspeOffset == 0 ? 1 : 0;
                _corpseEyeTicks = (long)Time.Ticks + 750;
                _eyeGumpPic.Graphic = (ushort)(0x0045 + _eyeCorspeOffset);
                float scale = GetScale();
                _eyeGumpPic.Width = (int)(_eyeGumpPic.Width * scale);
                _eyeGumpPic.Height = (int)(_eyeGumpPic.Height * scale);
            }
        }

        protected override void UpdateContents()
        {
            if (_gridView != null)
            {
                _gridPage = _gridView.CurrentPage;
                _gridScroll = _gridView.ScrollValue;
            }

            Clear();
            _layoutAllowsOutside = false;
            BuildGump();

            Entity container = World.Get(LocalSerial);

            if (container != null && !container.IsEmpty && _hideIfEmpty && !IsVisible)
            {
                IsVisible = true;
            }

            if (_gridView == null)
            {
                IsMinimized = IsMinimized;
                ItemsOnAdded();
            }
            // Grid branch: BuildGump already created and populated _gridView.
        }

        public override void Save(XmlTextWriter writer)
        {
            base.Save(writer);
            writer.WriteAttributeString("graphic", Graphic.ToString());
            writer.WriteAttributeString("isminimized", IsMinimized.ToString());
        }

        public override void Restore(XmlElement xml)
        {
            base.Restore(xml);
            // skip loading

            Client.Game.GetScene<GameScene>()?.DoubleClickDelayed(LocalSerial);

            Dispose();
        }

        private float GetScale()
        {
            return (IsChessboard || IsBackgammonBoard) ? 1f : UIManager.ContainerScale;
        }

        public override void HitTest(int x, int y, ref Control res)
        {
            base.HitTest(x, y, ref res);

            if (_layoutAllowsOutside)
            {
                ContainerLayoutHitTest.Outside(this, x, y, ref res, static c => c is ItemGump);
            }
        }

        private void ItemsOnAdded()
        {
            Entity container = World.Get(LocalSerial);

            if (container == null)
            {
                return;
            }

            bool is_corpse = container.Graphic == 0x2006;

            ContainerLayoutSection layout = IsChessboard || IsBackgammonBoard
                ? null
                : PluginContainerLayouts.Find(LocalSerial, World.Player?.FindItemByLayer(Layer.Backpack)?.Serial ?? 0);

            List<Item> arranged = layout != null ? new List<Item>() : null;

            for (LinkedObject i = container.Items; i != null; i = i.Next)
            {
                Item item = (Item)i;

                // NOTE: Switched from 'item.Layer' property which comes from server to 'ItemData.Layer' from tiledata.mul.
                //       In the past I found some issues using the server property.
                //       Probably lack of knowledge about some client behaviour.
                //       Remember it.

                if (item.Amount <= 0)
                {
                    continue;
                }

                var layer = (Layer)item.ItemData.Layer;

                if (is_corpse && item.Layer > 0 && !Constants.BAD_CONTAINER_LAYERS[(int)layer])
                {
                    continue;
                }

                // some items has layer = [face | beard | hair] and we need to check if it's a wearable item or not.
                // when the item is wearable we dont add it to the container.
                // Tested with --> client = 7.0.95.0 | graphic = 0x0A02
                if (
                    item.ItemData.IsWearable
                    && (layer == Layer.Face || layer == Layer.Beard || layer == Layer.Hair)
                )
                {
                    continue;
                }

                if (arranged != null)
                {
                    arranged.Add(item);
                }
                else
                {
                    AddItemControl(item, (short)item.X, (short)item.Y - (IsChessboard ? 20 : 0));
                }
            }

            if (arranged != null)
            {
                AddArrangedItems(layout, arranged);
            }
        }

        /// <summary>Adds the items where a plugin layout puts them. <c>item.X/Y</c> keep the server position.</summary>
        private void AddArrangedItems(ContainerLayoutSection layout, List<Item> items)
        {
            bool scaleItems = ProfileManager.CurrentProfile?.ScaleItemsInsideContainers == true;
            float scale = GetScale();
            var input = new List<ContainerLayoutItem>(items.Count);
            var bySerial = new Dictionary<uint, Item>(items.Count);

            foreach (Item item in items)
            {
                ref readonly var art = ref Client.Game.UO.Arts.GetArt(item.DisplayedGraphic);
                bool hasArt = art.Texture != null;

                (int width, int height) = PluginContainerLayoutEngine.ItemSize(
                    hasArt ? art.UV.Width : 0,
                    hasArt ? art.UV.Height : 0,
                    scaleItems,
                    scale
                );

                input.Add(new ContainerLayoutItem(item.Serial, item.Graphic, item.Hue, (short)item.X, (short)item.Y, width, height));
                bySerial[item.Serial] = item;
            }

            var bounds = new ContainerLayoutBounds(_data.Bounds.X, _data.Bounds.Y, _data.Bounds.Width, _data.Bounds.Height);

            _layoutAllowsOutside = layout.AllowOutside;

            foreach (ContainerLayoutPosition position in PluginContainerLayoutEngine.Arrange(input, layout, bounds, LocalSerial))
            {
                AddItemControl(bySerial[position.Serial], position.X, position.Y);
            }
        }

        /// <summary><paramref name="x"/> and <paramref name="y"/> are unscaled container coordinates.</summary>
        private void AddItemControl(Item item, int x, int y)
        {
            ItemGump itemControl = new ItemGump(
                this,
                item.Serial,
                (ushort)(
                    item.DisplayedGraphic
                    - ((IsChessboard || IsBackgammonBoard) ? Constants.ITEM_GUMP_TEXTURE_OFFSET : 0)
                ),
                item.Hue,
                item.X,
                item.Y,
                (IsChessboard || IsBackgammonBoard)
            );

            itemControl.IsVisible = !IsMinimized;

            float scale = GetScale();

            if (
                ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.ScaleItemsInsideContainers
            )
            {
                itemControl.Width = (int)(itemControl.Width * scale);
                itemControl.Height = (int)(itemControl.Height * scale);
            }

            itemControl.X = (int)(x * scale);
            itemControl.Y = (int)(y * scale);

            Add(itemControl);
        }

        public void CheckItemControlPosition(Item item)
        {
            if (
                ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.AllowItemsOutsideContainerBounds
            )
            {
                return;
            }

            Rectangle dataBounds = _data.Bounds;

            int boundX = dataBounds.X;
            int boundY = dataBounds.Y;
            int boundWidth = dataBounds.Width;
            int boundHeight = dataBounds.Height + (IsChessboard ? 20 : 0);

            ref readonly var spriteInfo = ref (
                (IsChessboard || IsBackgammonBoard)
                    ? ref Client.Game.UO.Gumps.GetGump(
                        (ushort)(
                            item.DisplayedGraphic
                            - Constants.ITEM_GUMP_TEXTURE_OFFSET
                        )
                    )
                    : ref Client.Game.UO.Arts.GetArt(item.DisplayedGraphic)
            );

            if (spriteInfo.Texture != null)
            {
                float scale = GetScale();

                boundWidth -= (int)(spriteInfo.UV.Width / scale);
                boundHeight -= (int)(spriteInfo.UV.Height / scale);
            }

            if (item.X < boundX)
            {
                item.X = (ushort)boundX;
            }
            else if (item.X > boundWidth)
            {
                item.X = (ushort)boundWidth;
            }

            if (item.Y < boundY)
            {
                item.Y = (ushort)boundY;
            }
            else if (item.Y > boundHeight)
            {
                item.Y = (ushort)boundHeight;
            }
        }

        public override bool AddToRenderLists(RenderLists renderLists, int x, int y, ref float layerDepthRef)
        {
            base.AddToRenderLists(renderLists, x, y, ref layerDepthRef);
            float layerDepth = layerDepthRef;

            if (CUOEnviroment.Debug && !IsMinimized && _gridView == null)
            {
                Rectangle bounds = _data.Bounds;
                float scale = GetScale();
                ushort boundX = (ushort)(bounds.X * scale);
                ushort boundY = (ushort)(bounds.Y * scale);
                ushort boundWidth = (ushort)(bounds.Width * scale);
                ushort boundHeight = (ushort)(bounds.Height * scale);

                Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

                renderLists.AddGumpNoAtlas(
                    batcher =>
                    {
                        batcher.DrawRectangle(
                            SolidColorTextureCache.GetTexture(Color.Red),
                            x + boundX,
                            y + boundY,
                            boundWidth - boundX,
                            boundHeight - boundY,
                            hueVector,
                            layerDepth
                        );
                        return true;
                    }
                );
            }

            return true;
        }

        public override void Dispose()
        {
            Item item = World.Items.Get(LocalSerial);

            if (item != null)
            {
                if (
                    World.Player != null
                    && ProfileManager.CurrentProfile?.OverrideContainerLocationSetting == 3
                )
                {
                    UIManager.SavePosition(item, Location);
                }

                for (LinkedObject i = item.Items; i != null; i = i.Next)
                {
                    Item child = (Item)i;

                    if (
                        child.Container == item
                        && !World.ContainerManager.IsPinned(child.Serial)
                    )
                    {
                        UIManager.GetGump<ContainerGump>(child)?.Dispose();
                    }
                }
            }

            base.Dispose();
        }

        protected override void CloseWithRightClick()
        {
            // A pin promises that this container remains available. The pin can be
            // removed with its P shortcut before the gump is closed normally.
            if (World.ContainerManager.IsPinned(LocalSerial))
            {
                return;
            }

            base.CloseWithRightClick();

            if (_data.ClosedSound != 0)
            {
                Client.Game.Audio.PlaySound(_data.ClosedSound);
            }
        }

        protected override void OnDragEnd(int x, int y)
        {
            if (
                ProfileManager.CurrentProfile.OverrideContainerLocation
                && ProfileManager.CurrentProfile.OverrideContainerLocationSetting >= 2
            )
            {
                Point gumpCenter = new Point(X + (Width >> 1), Y + (Height >> 1));
                ProfileManager.CurrentProfile.OverrideContainerLocationPosition = gumpCenter;
            }

            base.OnDragEnd(x, y);
        }

        private class GumpPicContainer : GumpPic
        {
            public GumpPicContainer(int x, int y, ushort graphic, ushort hue)
                : base(x, y, graphic, hue) { }

            public override bool Contains(int x, int y)
            {
                float scale =
                    Graphic == 0x091A || Graphic == 0x092E ? 1f : UIManager.ContainerScale;

                x = (int)(x / scale);
                y = (int)(y / scale);

                return base.Contains(x, y);
            }
        }
    }
}
