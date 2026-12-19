using System.Threading;
using ourShareCal_WIN.Core;
using Velopack;

namespace ourShareCal_WIN;

public static class Program
{
    const string MutexName = "OurShareCal.SingleInstance";
    const string ShowEventName = "OurShareCal.ShowMain";

    [STAThread]
    public static void Main(string[] args)
    {
        // 설치·업데이트·삭제 때 Velopack 이 부르는 훅을 가장 먼저 처리한다
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => AutoStart.Set(false))
            .Run();

        // 개발용(OURSHARECAL_DEBUG_OPEN)으로 띄울 때는 설치된 앱이 켜져 있어도 따로 뜬다
        var dev = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OURSHARECAL_DEBUG_OPEN"));
        using var mutex = new Mutex(true, dev ? MutexName + ".Dev" : MutexName, out var first);
        if (!first && !dev)
        {
            // 이미 실행 중 → 그 창을 띄우고 끝낸다
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch (WaitHandleCannotBeOpenedException) { }
            return;
        }

        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var app = new App { StartInBackground = args.Contains("--background") };
        var listener = new Thread(() =>
        {
            try
            {
                while (showSignal.WaitOne())
                    app.Dispatcher.BeginInvoke(() => app.ShowMain());
            }
            catch (ObjectDisposedException) { }
        }) { IsBackground = true };
        listener.Start();

        app.InitializeComponent();
        app.Run();
    }
}
