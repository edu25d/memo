using System;
using System.Threading;
using System.Windows;

namespace KNote
{
    internal static class Program
    {
        private const string MutexName = "Local\\KNote_SingleInstance_Mutex_v1";
        private const string ActivateMessageName = "KNote_AddNote_Message_v1";

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                NativeMethods.SetProcessDPIAware();
            }
            catch
            {
                // Ignore if unavailable on older systems
            }

            uint singleInstanceMsg = NativeMethods.RegisterWindowMessage(ActivateMessageName);

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (singleInstanceMsg != 0)
                    {
                        NativeMethods.PostMessage(
                            NativeMethods.HWND_BROADCAST,
                            singleInstanceMsg,
                            IntPtr.Zero,
                            IntPtr.Zero);
                    }
                    return 0;
                }

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                OverlayManager overlayManager = new OverlayManager();
                TrayManager trayManager = null;
                HotkeyManager hotkeyManager = null;

                Action showHelp = delegate
                {
                    MessageBox.Show(
                        "K-Note — 화면 위 다정한 메모 노트\n\n" +
                        "• 새 노트 추가: Ctrl + Shift + M (또는 트레이 아이콘 더블클릭 / 상단 '+' 버튼)\n" +
                        "• 모든 노트 숨김/보이기: Ctrl + Shift + H\n" +
                        "• 창 이동: 상단 '⋮⋮ 이동' 드래그 또는 창 위에서 Alt + 드래그\n" +
                        "• 크기 조절: 노트 창 모서리 또는 테두리 드래그\n" +
                        "• 글자 크기: 상단 '가-'/'가+' 또는 Ctrl + 마우스 휠\n" +
                        "• 글자 폭 맞춤: 상단 '↔-'/'↔+'로 자간·폭 조절\n" +
                        "• 글자 정렬: 상단 정렬 버튼으로 왼쪽/가운데/오른쪽 전환 (우클릭 메뉴에서도 선택 가능)\n\n" +
                        "프로그램을 완전히 끝내려면 오른쪽 아래 트레이 아이콘에서 [종료]를 눌러주세요.",
                        "K-Note 사용 안내",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                };

                hotkeyManager = new HotkeyManager(singleInstanceMsg, delegate
                {
                    overlayManager.CreateMemo(null, null, null);
                });

                trayManager = new TrayManager(
                    delegate { overlayManager.CreateMemo(null, null, null); },
                    delegate { overlayManager.ToggleAllVisibility(); },
                    delegate { overlayManager.BringAllToFront(); },
                    delegate { overlayManager.CloseAll(); },
                    showHelp,
                    delegate { app.Shutdown(); });

                overlayManager.VisibilityStateChanged += delegate(bool visible)
                {
                    trayManager.UpdateVisibilityMenuText(visible);
                };

                bool mRegistered = hotkeyManager.Register(
                    NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT,
                    NativeMethods.VK_M,
                    delegate { overlayManager.CreateMemo(null, null, null); });

                hotkeyManager.Register(
                    NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT,
                    NativeMethods.VK_H,
                    delegate { overlayManager.ToggleAllVisibility(); });

                // Run sticky-note welcome sequence, then spawn 1 default note window
                IntroSequence.RunAndThen(delegate
                {
                    overlayManager.CreateMemo(null, null, null);
                });

                if (!mRegistered)
                {
                    trayManager.ShowBalloon(
                        "K-Note",
                        "Ctrl+Shift+M 단축키가 다른 프로그램과 겹쳐 트레이 메뉴를 이용해 주세요.");
                }

                app.Exit += delegate
                {
                    overlayManager.CloseAll();
                    if (hotkeyManager != null) hotkeyManager.Dispose();
                    if (trayManager != null) trayManager.Dispose();
                };

                return app.Run();
            }
        }
    }
}
