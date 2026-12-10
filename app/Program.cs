// 시작점: 나몰빼미를 켬. '--claude-hook <이벤트>' 로 부르면 Claude Code 훅으로만 동작하고 끝남
using System;
using System.IO;

namespace MySecretary
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length >= 1 && args[0] == "--claude-hook")
            {
                ClaudeHook.Run(args.Length > 1 ? args[1] : "");
                return 0;
            }
            Cfg.MoveOldFiles();
            if (SingleInstance.AlreadyRunning())
                return 0;
            var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Error(e.Exception);  // 창 없이 돌아서 오류를 보여 주지 않으니 data\error.log 에 남기고 계속
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error(e.ExceptionObject as Exception ?? new Exception("unknown"));
            app.Startup += (s, e) =>
            {
                try
                {
                    new Pet();
                }
                catch (Exception ex)
                {
                    Log.Error(ex);
                    string msg = File.Exists(Cfg.CHAR_PNG) ? ex.Message
                        : $"캐릭터 그림이 없어요.\n{Cfg.CHAR_PNG}\n에 배경이 투명한 PNG 한 장을 character.png 로 넣어 주세요.";
                    System.Windows.MessageBox.Show(msg, "나몰빼미", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    app.Shutdown(1);
                }
            };
            return app.Run();
        }
    }
}
