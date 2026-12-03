using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Client.Main.Controls.UI.Common;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Client.Main.Controls.UI;

class OptionControl : OptionLabelButton
{
    public new event EventHandler<KeyValuePair<string, int>> Click;
    public KeyValuePair<string, int> Option { get; set; } = new();
    public override bool OnClick()
    {
        Click?.Invoke(this, Option);
        return Click != null;
    }
}

public class OptionPickerControl : UIControl
{
    // CONSTANTS
    int LIST_PADDING_TOP = 10;
    int LIST_PADDING_LEFT = 10;
    int LIST_PADDING_RIGHT = 2;
    int LIST_PADDING_BOTTOM = 10;
    int LIST_GAP = 3;
    int LIST_ITEM_HEIGHT = 29;

    int SCROLLBAR_WIDTH = 18;

    // FLAGS
    bool isInitialized = false;


    // PROPS
    
    private int itemsVisible = 6;
    public int ItemsVisible
    {
        get => itemsVisible;
        set
        {
            if (itemsVisible == value) return;
            itemsVisible = value;
            RefreshScrollableUI();
        }
    }
    private ushort listItemWidth = 180;
    public ushort ListItemWidth
    {
        get => listItemWidth;
        set
        {
            if (listItemWidth == value) return;
            listItemWidth = value;
            RefreshList();
            RefreshScrollableUI();
        }
    }
    private int _currentScrollOffset;
    public int CurrentScrollOffset
    {
        get => _currentScrollOffset;
        set => _currentScrollOffset = value;
    }

    private List<KeyValuePair<string, int>> options;
    public List<KeyValuePair<string, int>> Options
    {
        get => options;
        set
        {
            options = value;
            if (!isInitialized) return;
            RefreshList();
            UpdateScrollbarState();
        }
    }
    private List<OptionControl> CachedOptionControls = [];

    private KeyValuePair<string, int>? _value;
    public KeyValuePair<string, int>? Value
    {
        get => _value;
        set
        {
            if (
                _value.HasValue && value.HasValue
                && _value?.Key == value?.Key
                && _value?.Value == value?.Value
            ) return;
            _value = value;
            RefreshOptionSelectedState();
        } 
    }

    private const int PAGER_HEIGHT = 30;
    private ScrollBarControl _scrollBar;
    private ButtonControl _prevPageButton;
    private ButtonControl _nextPageButton;

    public event EventHandler<KeyValuePair<string, int>?> ValueChanged;
    public OptionPickerControl()
    {
        AutoViewSize = false;
        Interactive = true;
        ViewSize = new Point(
            LIST_PADDING_LEFT + ListItemWidth + LIST_PADDING_RIGHT + SCROLLBAR_WIDTH,
            LIST_PADDING_TOP + LIST_PADDING_BOTTOM + LIST_ITEM_HEIGHT * ItemsVisible + LIST_GAP * ItemsVisible - LIST_GAP
        );
        _scrollBar = new ScrollBarControl(minThumbHeight: 32)
        {
            X = LIST_PADDING_LEFT + ListItemWidth,
            Y = LIST_PADDING_TOP,
            Height = LIST_ITEM_HEIGHT * ItemsVisible + LIST_GAP * ItemsVisible - LIST_GAP,
            Width = SCROLLBAR_WIDTH,
            Visible = false,
            ThumbHeightAdjustmentFactor = 0.2f
        };
        _scrollBar.ValueChanged += (s, e) => OnScrollChanged();
        Controls.Add(_scrollBar);

        _prevPageButton = new ButtonControl
        {
            Text = Localization.Loc.IsChinese ? "< 上页" : "< Prev",
            FontSize = 11f,
            ViewSize = new Point(72, 26),
            ControlSize = new Point(72, 26),
            AutoViewSize = false,
            Visible = false,
            BackgroundColor = new Color(36, 42, 56, 220),
            HoverBackgroundColor = new Color(54, 64, 86, 235),
            PressedBackgroundColor = new Color(28, 34, 46, 240),
            BorderColor = new Color(110, 128, 165, 210),
            BorderThickness = 1,
            TextColor = new Color(235, 225, 195),
        };
        _prevPageButton.Click += (s, e) =>
        {
            if (_scrollBar != null)
                _scrollBar.Value = Math.Max(_scrollBar.Min, _scrollBar.Value - Math.Max(1, ItemsVisible - 1));
        };
        Controls.Add(_prevPageButton);

        _nextPageButton = new ButtonControl
        {
            Text = Localization.Loc.IsChinese ? "下页 >" : "Next >",
            FontSize = 11f,
            ViewSize = new Point(72, 26),
            ControlSize = new Point(72, 26),
            AutoViewSize = false,
            Visible = false,
            BackgroundColor = new Color(36, 42, 56, 220),
            HoverBackgroundColor = new Color(54, 64, 86, 235),
            PressedBackgroundColor = new Color(28, 34, 46, 240),
            BorderColor = new Color(110, 128, 165, 210),
            BorderThickness = 1,
            TextColor = new Color(235, 225, 195),
        };
        _nextPageButton.Click += (s, e) =>
        {
            if (_scrollBar != null)
                _scrollBar.Value = Math.Min(_scrollBar.Max, _scrollBar.Value + Math.Max(1, ItemsVisible - 1));
        };
        Controls.Add(_nextPageButton);
        // BackgroundColor = Color.Black;
    }

    public override async Task Initialize()
    {

        RefreshList();
        await base.Initialize();
        isInitialized = true;
    }

    private void OnScrollChanged()
    {
        if (_currentScrollOffset != _scrollBar.Value)
        {
            _currentScrollOffset = _scrollBar.Value;
            RefreshOptionsVisibility();
            UpdatePagerButtons();
        }
    }
    private void OnOptionClick(object sender, KeyValuePair<string, int> e)
    {
        Value = e;
        ValueChanged?.Invoke(this, Value);
    }

    public override bool ProcessMouseScroll(int scrollDelta)
    {
        if (!Visible || !IsMouseOver) // only process if visible and mouse is over this control
            return false;
        int scrollDirection = scrollDelta > 0 ? 1 : -1;

        if (_scrollBar != null && _scrollBar.Visible && _scrollBar.IsMouseOver)
        {
            // if the scrollbar handles it, then the OptionPickerDialog also considers it handled.
            if (_scrollBar.ProcessMouseScroll(scrollDirection))
            {
                return true;
            }
        }
        // scrollbar didn't handle (or wasn't applicable), the OptionPickerDialog itself doesn't have other scrollable content here.
        // However, if it had its own direct scrollable list without a scrollbar, logic would go here.
        // For now, if mouse is over the window but not its scrollbar, and scroll happens,
        // we could argue it's still "consuming" it for this window context even if no direct action.
        // But return false if no action taken by the window itself.
        // For simplicity and to prevent pass-through if the window is clearly the focus:
        if (Options != null && Options.Count > ItemsVisible)
        {
            _scrollBar.Value = Math.Clamp(_scrollBar.Value - scrollDirection, _scrollBar.Min, _scrollBar.Max);
            return true;
        }

        return false; // window didn't use the scroll (e.g., no scrollbar visible)
    }


    private void UpdateScrollbarState()
    {
        bool needsScrollbar = Options != null && Options.Count > ItemsVisible;

        if (_scrollBar.Visible)
        {
            _scrollBar.Visible = false;
        }

        if (needsScrollbar)
        {
            _scrollBar.Min = 0;
            _scrollBar.Max = Math.Max(0, Options.Count - ItemsVisible);
            _scrollBar.Value = _currentScrollOffset;
            _scrollBar.SetListMetrics(ItemsVisible, Options.Count);
        }

        RefreshScrollableUI();
        UpdatePagerButtons();
    }

    private void UpdatePagerButtons()
    {
        bool needsPages = Options != null && Options.Count > ItemsVisible;
        if (_prevPageButton != null)
        {
            _prevPageButton.Visible = needsPages;
            _prevPageButton.Enabled = needsPages && _currentScrollOffset > 0;
            _prevPageButton.Alpha = _prevPageButton.Enabled ? 1f : 0.45f;
        }
        if (_nextPageButton != null)
        {
            int maxOffset = Options != null ? Math.Max(0, Options.Count - ItemsVisible) : 0;
            _nextPageButton.Visible = needsPages;
            _nextPageButton.Enabled = needsPages && _currentScrollOffset < maxOffset;
            _nextPageButton.Alpha = _nextPageButton.Enabled ? 1f : 0.45f;
        }
    }

    void RefreshList()
    {
        var optionControls = Controls.OfType<OptionControl>().ToList(); // copy to avoid modifying during iteration
        foreach (var optionControl in optionControls)
        {
            Controls.Remove(optionControl);
            optionControl.Click -= OnOptionClick;
            optionControl.Dispose();
        }
        CachedOptionControls = [];
        if (Options == null || Options.Count < 1)
        {
            return;
        }
        foreach (var option in Options)
        {
            OptionControl optionControl = new OptionControl()
            {
                Label = new LabelControl
                {
                    Text = option.Key,
                    Align = Models.ControlAlign.VerticalCenter,
                    X = 8 + 15 + 5,
                },
                X = LIST_PADDING_LEFT,
                Option = option,
                Visible = false,
            };
            if (ListItemWidth != 180)
            {
                optionControl.TileWidth = ListItemWidth;
                optionControl.ViewSize = new Point(ListItemWidth, 29);
                optionControl.BorderColor = new Color(0xff, 0xff, 0xff, 0x4);
                optionControl.BorderThickness = 1;
                optionControl.BackgroundColor = new Color(0x44, 0x44, 0x44);
            }
            optionControl.Click += OnOptionClick;
            Controls.Add(optionControl);
            CachedOptionControls.Add(optionControl);

        }
        RefreshOptionsVisibility();
    }

    void RefreshScrollableUI()
    {
        bool needsPages = Options != null && Options.Count > ItemsVisible;
        int listHeight = LIST_ITEM_HEIGHT * ItemsVisible + LIST_GAP * ItemsVisible - LIST_GAP;
        int totalWidth = LIST_PADDING_LEFT + ListItemWidth + LIST_PADDING_RIGHT + (needsPages ? 0 : SCROLLBAR_WIDTH);
        int totalHeight = LIST_PADDING_TOP + LIST_PADDING_BOTTOM + listHeight + (needsPages ? PAGER_HEIGHT : 0);
        ViewSize = new Point(totalWidth, totalHeight);
        ControlSize = ViewSize;
        _scrollBar.X = LIST_PADDING_LEFT + ListItemWidth;
        _scrollBar.Height = listHeight;

        if (_prevPageButton != null && _nextPageButton != null)
        {
            int btnY = LIST_PADDING_TOP + listHeight + 4;
            int btnW = Math.Clamp((ListItemWidth - 8) / 2, 56, 86);
            _prevPageButton.X = LIST_PADDING_LEFT;
            _prevPageButton.Y = btnY;
            _prevPageButton.ViewSize = new Point(btnW, 26);
            _prevPageButton.ControlSize = new Point(btnW, 26);

            _nextPageButton.X = LIST_PADDING_LEFT + ListItemWidth - btnW;
            _nextPageButton.Y = btnY;
            _nextPageButton.ViewSize = new Point(btnW, 26);
            _nextPageButton.ControlSize = new Point(btnW, 26);
        }
    }

    void RefreshOptionsVisibility()
    {
        int itemY = LIST_PADDING_TOP;
        for (int i = 0; i < CachedOptionControls.Count; i++)
        {
            var item = CachedOptionControls[i];
            bool visible = i >= CurrentScrollOffset && i < CurrentScrollOffset + ItemsVisible;
            if (!visible)
            {
                item.Visible = false;
                continue;
            }
            item.Y = itemY;
            item.Visible = true;
            itemY += LIST_GAP + LIST_ITEM_HEIGHT;
        }
    }
    void RefreshOptionSelectedState()
    {
        for (int i = 0; i < CachedOptionControls.Count; i++)
        {
            var item = CachedOptionControls[i];
            item.Checked = Value != null && item.Option.Key == Value?.Key && item.Option.Value == Value?.Value;
            if (!item.Checked)
            {
                item.Label.TextColor = Color.WhiteSmoke;
                continue;
            }
            item.Label.TextColor = Color.Gold;
        }
    }
}
