#nullable enable
using Android.App;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Client.Main;
using Client.Main.Controls.UI;
using System;
using System.Linq;
using System.Threading;

namespace MuAndroid
{
    public class AndroidTextFieldControl : TextFieldControl
    {
        private int _dialogOpen;

        public override void OnFocus()
        {
            base.OnFocus();

            var activity = MainActivity.Instance;
            if (activity == null || activity.IsFinishing || activity.IsDestroyed)
                return;

            if (Interlocked.Exchange(ref _dialogOpen, 1) != 0)
                return;

            string labelText = !string.IsNullOrWhiteSpace(Label) ? Label.Trim() : string.Empty;
            string hint = !string.IsNullOrWhiteSpace(Placeholder)
                ? Placeholder
                : (MaskValue ? "输入密码" : (NumericOnly ? "输入数字" : "点击输入"));
            string currentValue = Value ?? string.Empty;
            bool isPassword = MaskValue;
            bool numericOnly = NumericOnly;
            bool showQuickZen = ShowQuickZenButtons && numericOnly && !isPassword;
            bool isChatSubmit = !isPassword && !numericOnly &&
                                (labelText == "发送聊天消息" || labelText == "Chat Message");

            activity.RunOnUiThread(() =>
            {
                try
                {
                    if (activity.IsFinishing || activity.IsDestroyed)
                    {
                        Interlocked.Exchange(ref _dialogOpen, 0);
                        return;
                    }

                    float density = activity.Resources!.DisplayMetrics!.Density;
                    int Dp(float v) => Math.Max(1, (int)MathF.Round(v * density));

                    static GradientDrawable MakeRoundedRect(Android.Graphics.Color fill, Android.Graphics.Color stroke, int radiusPx, int strokePx = 1)
                    {
                        var gd = new GradientDrawable();
                        gd.SetColor(fill);
                        gd.SetCornerRadius(radiusPx);
                        if (strokePx > 0)
                            gd.SetStroke(strokePx, stroke);
                        return gd;
                    }

                    var root = new LinearLayout(activity)
                    {
                        Orientation = Orientation.Vertical
                    };
                    root.SetBackgroundColor(Android.Graphics.Color.Argb(236, 16, 18, 24));

                    // Slim antique-gold top hairline separating the floating bar from the live game view above
                    var topHairline = new View(activity);
                    topHairline.SetBackgroundColor(Android.Graphics.Color.Argb(215, 188, 152, 88));
                    root.AddView(topHairline, new LinearLayout.LayoutParams(
                        ViewGroup.LayoutParams.MatchParent,
                        Dp(1)));

                    var content = new LinearLayout(activity)
                    {
                        Orientation = Orientation.Vertical
                    };
                    content.SetPadding(Dp(12), Dp(6), Dp(12), Dp(6));
                    root.AddView(content, new LinearLayout.LayoutParams(
                        ViewGroup.LayoutParams.MatchParent,
                        ViewGroup.LayoutParams.WrapContent));

                    InputTypes inputType = (isPassword, numericOnly) switch
                    {
                        (true, true) => InputTypes.ClassNumber | InputTypes.NumberVariationPassword,
                        (false, true) => InputTypes.ClassNumber,
                        (true, false) => InputTypes.ClassText | InputTypes.TextVariationPassword,
                        _ => InputTypes.ClassText
                    };

                    var editText = new EditText(activity)
                    {
                        Text = currentValue,
                        Hint = hint,
                        InputType = inputType
                    };
                    editText.SetTextSize(ComplexUnitType.Sp, 14f);
                    editText.SetTextColor(Android.Graphics.Color.White);
                    editText.SetHintTextColor(Android.Graphics.Color.Rgb(156, 166, 184));
                    editText.Background = MakeRoundedRect(
                        Android.Graphics.Color.Rgb(28, 33, 44),
                        Android.Graphics.Color.Rgb(98, 108, 128),
                        Dp(5),
                        Dp(1));
                    editText.SetPadding(Dp(10), Dp(2), Dp(10), Dp(2));
                    editText.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
                    editText.SetSingleLine(true);
                    editText.SetHorizontallyScrolling(true);
                    editText.Focusable = true;
                    editText.FocusableInTouchMode = true;
                    editText.Enabled = true;
                    // CRITICAL: Prevent Android landscape IME fullscreen extract overlay from covering the game screen.
                    ImeAction baseAction = isChatSubmit ? ImeAction.Send : ImeAction.Done;
                    editText.ImeOptions = baseAction | (ImeAction)ImeFlags.NoExtractUi | (ImeAction)ImeFlags.NoFullscreen;
                    editText.SetSelection(editText.Text?.Length ?? 0);

                    if (showQuickZen)
                    {
                        var chipRow = new LinearLayout(activity)
                        {
                            Orientation = Orientation.Horizontal
                        };
                        var rowParams = new LinearLayout.LayoutParams(
                            ViewGroup.LayoutParams.MatchParent,
                            ViewGroup.LayoutParams.WrapContent)
                        {
                            BottomMargin = Dp(5)
                        };

                        (string label, long delta)[] chips =
                        {
                            ("+10万", 100_000L),
                            ("+100万", 1_000_000L),
                            ("+1000万", 10_000_000L),
                            ("+1亿", 100_000_000L)
                        };

                        foreach (var (chipLabel, delta) in chips)
                        {
                            var btn = new Button(activity)
                            {
                                Text = chipLabel
                            };
                            btn.SetAllCaps(false);
                            btn.SetMinHeight(0);
                            btn.SetMinimumHeight(0);
                            btn.SetMinWidth(0);
                            btn.SetMinimumWidth(0);
                            btn.SetTextSize(ComplexUnitType.Sp, 12f);
                            btn.SetTextColor(Android.Graphics.Color.Rgb(255, 224, 130));
                            btn.Background = MakeRoundedRect(
                                Android.Graphics.Color.Rgb(42, 47, 60),
                                Android.Graphics.Color.Rgb(118, 104, 72),
                                Dp(4),
                                Dp(1));
                            btn.SetPadding(Dp(6), Dp(4), Dp(6), Dp(4));
                            btn.Click += (_, _) =>
                            {
                                string digits = new string((editText.Text ?? string.Empty).Where(char.IsDigit).ToArray());
                                long cur = long.TryParse(digits, out long parsed) ? parsed : 0L;
                                long next = Math.Min(2_000_000_000L, cur + delta);
                                editText.Text = next.ToString();
                                editText.SetSelection(editText.Text?.Length ?? 0);
                            };
                            var lp = new LinearLayout.LayoutParams(0, Dp(28), 1f)
                            {
                                LeftMargin = Dp(3),
                                RightMargin = Dp(3)
                            };
                            chipRow.AddView(btn, lp);
                        }

                        content.AddView(chipRow, rowParams);
                    }

                    // Single compact horizontal bar: [Label?] [EditText] [清空] [发送/确定] [×]
                    var inputRow = new LinearLayout(activity)
                    {
                        Orientation = Orientation.Horizontal
                    };
                    inputRow.SetGravity(GravityFlags.CenterVertical);

                    if (!string.IsNullOrEmpty(labelText))
                    {
                        var labelView = new TextView(activity)
                        {
                            Text = labelText
                        };
                        labelView.SetSingleLine(true);
                        labelView.SetTextSize(ComplexUnitType.Sp, 12f);
                        labelView.SetTextColor(Android.Graphics.Color.Rgb(236, 206, 132));
                        var labelLp = new LinearLayout.LayoutParams(
                            ViewGroup.LayoutParams.WrapContent,
                            ViewGroup.LayoutParams.WrapContent)
                        {
                            RightMargin = Dp(8)
                        };
                        inputRow.AddView(labelView, labelLp);
                    }

                    var editLp = new LinearLayout.LayoutParams(0, Dp(38), 1f);
                    inputRow.AddView(editText, editLp);

                    Button MakeActionButton(string text, Android.Graphics.Color bg, Android.Graphics.Color border, Android.Graphics.Color textColor, int minWidthDp)
                    {
                        var b = new Button(activity)
                        {
                            Text = text
                        };
                        b.SetAllCaps(false);
                        b.SetMinHeight(0);
                        b.SetMinimumHeight(0);
                        b.SetMinWidth(Dp(minWidthDp));
                        b.SetMinimumWidth(Dp(minWidthDp));
                        b.SetTextSize(ComplexUnitType.Sp, 12.5f);
                        b.SetTextColor(textColor);
                        b.Background = MakeRoundedRect(bg, border, Dp(5), Dp(1));
                        b.SetPadding(Dp(10), 0, Dp(10), 0);
                        return b;
                    }

                    var clearBtn = MakeActionButton(
                        "清空",
                        Android.Graphics.Color.Rgb(42, 46, 58),
                        Android.Graphics.Color.Rgb(96, 104, 122),
                        Android.Graphics.Color.Rgb(218, 222, 232),
                        46);
                    var confirmBtn = MakeActionButton(
                        isChatSubmit ? "发送" : "确定",
                        Android.Graphics.Color.Rgb(152, 112, 42),
                        Android.Graphics.Color.Rgb(232, 196, 118),
                        Android.Graphics.Color.White,
                        56);
                    var cancelBtn = MakeActionButton(
                        "×",
                        Android.Graphics.Color.Rgb(86, 36, 38),
                        Android.Graphics.Color.Rgb(178, 98, 96),
                        Android.Graphics.Color.Rgb(255, 228, 224),
                        34);

                    var btnLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(34))
                    {
                        LeftMargin = Dp(6)
                    };
                    var confirmLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(34))
                    {
                        LeftMargin = Dp(6)
                    };
                    var cancelLp = new LinearLayout.LayoutParams(Dp(34), Dp(34))
                    {
                        LeftMargin = Dp(6)
                    };
                    inputRow.AddView(clearBtn, btnLp);
                    inputRow.AddView(confirmBtn, confirmLp);
                    inputRow.AddView(cancelBtn, cancelLp);

                    content.AddView(inputRow, new LinearLayout.LayoutParams(
                        ViewGroup.LayoutParams.MatchParent,
                        ViewGroup.LayoutParams.WrapContent));

                    var dialog = new Dialog(activity, Android.Resource.Style.ThemeDeviceDefaultDialog);
                    dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
                    dialog.SetContentView(root);
                    dialog.SetCancelable(true);
                    dialog.SetCanceledOnTouchOutside(true);

                    void HideImeNow()
                    {
                        try
                        {
                            var imm = activity.GetSystemService(Android.Content.Context.InputMethodService) as InputMethodManager;
                            if (editText.WindowToken != null)
                                imm?.HideSoftInputFromWindow(editText.WindowToken, HideSoftInputFlags.None);
                        }
                        catch
                        {
                            // Ignore IME hide failures on teardown.
                        }
                    }

                    bool commitHandled = false;
                    void CommitAndClose(bool triggerEnter)
                    {
                        if (commitHandled)
                            return;
                        commitHandled = true;
                        string entered = editText.Text ?? string.Empty;
                        HideImeNow();
                        // Enqueue value update BEFORE Dismiss() so OnBlur never outruns Value assignment.
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            Value = entered;
                            OnValueChanged();
                            if (triggerEnter && !string.IsNullOrWhiteSpace(entered))
                                OnEnterKeyPressed();
                            OnBlur();
                        });
                        dialog.Dismiss();
                    }

                    void ShowImeNow()
                    {
                        editText.RequestFocus();
                        if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.R)
                        {
                            dialog.Window?.InsetsController?.Show(WindowInsets.Type.Ime());
                        }
                        var imm = activity.GetSystemService(Android.Content.Context.InputMethodService) as InputMethodManager;
                        imm?.ShowSoftInput(editText, ShowFlags.Forced);
                    }

                    clearBtn.Click += (_, _) =>
                    {
                        editText.Text = string.Empty;
                        ShowImeNow();
                    };
                    confirmBtn.Click += (_, _) => CommitAndClose(triggerEnter: isChatSubmit);
                    cancelBtn.Click += (_, _) =>
                    {
                        HideImeNow();
                        dialog.Dismiss();
                    };

                    editText.EditorAction += (_, args) =>
                    {
                        if (args.ActionId is ImeAction.Done or ImeAction.Send or ImeAction.Go or ImeAction.Search)
                        {
                            args.Handled = true;
                            CommitAndClose(triggerEnter: true);
                        }
                    };
                    dialog.DismissEvent += (_, _) =>
                    {
                        HideImeNow();
                        Interlocked.Exchange(ref _dialogOpen, 0);
                        if (!commitHandled)
                            MuGame.ScheduleOnMainThread(OnBlur);
                    };

                    if (dialog.Window != null)
                    {
                        dialog.Window.SetBackgroundDrawable(new ColorDrawable(Android.Graphics.Color.Transparent));
                        dialog.Window.ClearFlags(
                            WindowManagerFlags.DimBehind |
                            WindowManagerFlags.NotFocusable |
                            WindowManagerFlags.AltFocusableIm);
                        dialog.Window.SetSoftInputMode(SoftInput.StateAlwaysVisible | SoftInput.AdjustResize);
                    }

                    dialog.Show();

                    if (dialog.Window != null)
                    {
                        dialog.Window.DecorView?.SetPadding(0, 0, 0, 0);
                        dialog.Window.SetGravity(GravityFlags.Bottom | GravityFlags.FillHorizontal);
                        dialog.Window.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
                    }

                    editText.Click += (_, _) => ShowImeNow();
                    editText.RequestFocus();
                    editText.PostDelayed(ShowImeNow, 80);
                }
                catch
                {
                    Interlocked.Exchange(ref _dialogOpen, 0);
                }
            });
        }
    }
}
