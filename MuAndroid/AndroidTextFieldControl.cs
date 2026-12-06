#nullable enable
using Android.App;
using Android.Text;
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

            string title = !string.IsNullOrWhiteSpace(Label)
                ? Label
                : (MaskValue ? "请输入密码" : (NumericOnly ? "请输入数字" : "请输入内容"));
            string hint = !string.IsNullOrWhiteSpace(Placeholder)
                ? Placeholder
                : (MaskValue ? "输入密码" : (NumericOnly ? "输入数字" : "点击输入"));
            string currentValue = Value ?? string.Empty;
            bool isPassword = MaskValue;
            bool numericOnly = NumericOnly;
            bool showQuickZen = ShowQuickZenButtons && numericOnly && !isPassword;

            activity.RunOnUiThread(() =>
            {
                try
                {
                    if (activity.IsFinishing || activity.IsDestroyed)
                    {
                        Interlocked.Exchange(ref _dialogOpen, 0);
                        return;
                    }

                    var container = new LinearLayout(activity)
                    {
                        Orientation = Orientation.Vertical
                    };
                    float density = activity.Resources!.DisplayMetrics!.Density;
                    int padX = (int)(20 * density);
                    int padY = (int)(12 * density);
                    int innerPad = (int)(10 * density);
                    container.SetPadding(padX, padY, padX, padY / 2);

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
                    editText.SetTextColor(Android.Graphics.Color.White);
                    editText.SetHintTextColor(Android.Graphics.Color.Rgb(165, 175, 190));
                    editText.SetBackgroundColor(Android.Graphics.Color.Rgb(30, 35, 46));
                    editText.SetPadding(innerPad, innerPad, innerPad, innerPad);
                    editText.SetSingleLine(true);
                    editText.Focusable = true;
                    editText.FocusableInTouchMode = true;
                    editText.Enabled = true;
                    editText.ImeOptions = ImeAction.Done;
                    editText.SetSelection(editText.Text?.Length ?? 0);
                    container.AddView(editText, new LinearLayout.LayoutParams(
                        ViewGroup.LayoutParams.MatchParent,
                        ViewGroup.LayoutParams.WrapContent));

                    if (showQuickZen)
                    {
                        var chipRow = new LinearLayout(activity)
                        {
                            Orientation = Orientation.Horizontal
                        };
                        var rowParams = new LinearLayout.LayoutParams(
                            ViewGroup.LayoutParams.MatchParent,
                            ViewGroup.LayoutParams.WrapContent);
                        rowParams.TopMargin = (int)(8 * density);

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
                            btn.SetTextSize(Android.Util.ComplexUnitType.Sp, 12f);
                            btn.SetTextColor(Android.Graphics.Color.Rgb(255, 224, 130));
                            btn.SetBackgroundColor(Android.Graphics.Color.Rgb(46, 52, 66));
                            btn.SetPadding(4, 6, 4, 6);
                            btn.Click += (_, _) =>
                            {
                                string digits = new string((editText.Text ?? string.Empty).Where(char.IsDigit).ToArray());
                                long cur = long.TryParse(digits, out long parsed) ? parsed : 0L;
                                long next = Math.Min(2_000_000_000L, cur + delta);
                                editText.Text = next.ToString();
                                editText.SetSelection(editText.Text?.Length ?? 0);
                            };
                            var lp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
                            lp.LeftMargin = (int)(3 * density);
                            lp.RightMargin = (int)(3 * density);
                            chipRow.AddView(btn, lp);
                        }

                        container.AddView(chipRow, rowParams);
                    }

                    AlertDialog? dialog = null;
                    bool commitHandled = false;
                    void CommitAndClose(bool triggerEnter)
                    {
                        if (commitHandled)
                            return;
                        commitHandled = true;
                        string entered = editText.Text ?? string.Empty;
                        // Enqueue value update BEFORE Dismiss() so OnBlur never outruns Value assignment.
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            Value = entered;
                            OnValueChanged();
                            if (triggerEnter && !string.IsNullOrWhiteSpace(entered))
                                OnEnterKeyPressed();
                            OnBlur();
                        });
                        dialog?.Dismiss();
                    }

                    var builder = new AlertDialog.Builder(activity, Android.Resource.Style.ThemeDeviceDefaultDialogAlert)
                        .SetTitle(title)
                        .SetView(container)
                        .SetCancelable(true)
                        .SetPositiveButton("确定", (_, _) => CommitAndClose(triggerEnter: false))
                        .SetNeutralButton("清空", (_, _) => { })
                        .SetNegativeButton("取消", (_, _) => { });

                    dialog = builder.Create()!;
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
                        Interlocked.Exchange(ref _dialogOpen, 0);
                        if (!commitHandled)
                            MuGame.ScheduleOnMainThread(OnBlur);
                    };
                    dialog.Window?.ClearFlags(WindowManagerFlags.NotFocusable | WindowManagerFlags.AltFocusableIm);
                    dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysVisible);
                    dialog.Show();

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

                    var clearBtn = dialog.GetButton((int)Android.Content.DialogButtonType.Neutral);
                    if (clearBtn != null)
                    {
                        clearBtn.Click += (_, _) =>
                        {
                            editText.Text = string.Empty;
                            ShowImeNow();
                        };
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
