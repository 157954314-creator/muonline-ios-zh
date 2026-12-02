#nullable enable
using Android.App;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Client.Main;
using Client.Main.Controls.UI;
using System;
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
                : (MaskValue ? "请输入密码" : "请输入内容");
            string hint = !string.IsNullOrWhiteSpace(Placeholder)
                ? Placeholder
                : (MaskValue ? "输入密码" : "点击输入");
            string currentValue = Value ?? string.Empty;
            bool isPassword = MaskValue;

            activity.RunOnUiThread(() =>
            {
                try
                {
                    if (activity.IsFinishing || activity.IsDestroyed)
                    {
                        Interlocked.Exchange(ref _dialogOpen, 0);
                        return;
                    }

                    var container = new FrameLayout(activity);
                    float density = activity.Resources!.DisplayMetrics!.Density;
                    int padX = (int)(20 * density);
                    int padY = (int)(12 * density);
                    int innerPad = (int)(10 * density);
                    container.SetPadding(padX, padY, padX, padY / 2);

                    var editText = new EditText(activity)
                    {
                        Text = currentValue,
                        Hint = hint,
                        InputType = isPassword
                            ? (InputTypes.ClassText | InputTypes.TextVariationPassword)
                            : InputTypes.ClassText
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
                    container.AddView(editText, new FrameLayout.LayoutParams(
                        ViewGroup.LayoutParams.MatchParent,
                        ViewGroup.LayoutParams.WrapContent));

                    AlertDialog? dialog = null;
                    void CommitAndClose(bool triggerEnter)
                    {
                        string entered = editText.Text ?? string.Empty;
                        dialog?.Dismiss();
                        MuGame.ScheduleOnMainThread(() =>
                        {
                            Value = entered;
                            OnValueChanged();
                            if (triggerEnter && !string.IsNullOrWhiteSpace(entered))
                                OnEnterKeyPressed();
                            OnBlur();
                        });
                    }

                    var builder = new AlertDialog.Builder(activity, Android.Resource.Style.ThemeDeviceDefaultDialogAlert)
                        .SetTitle(title)
                        .SetView(container)
                        .SetCancelable(true)
                        .SetPositiveButton("确定", (_, _) => CommitAndClose(triggerEnter: false))
                        .SetNeutralButton("清空", (_, _) => { })
                        .SetNegativeButton("取消", (_, _) =>
                        {
                            MuGame.ScheduleOnMainThread(OnBlur);
                        });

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
