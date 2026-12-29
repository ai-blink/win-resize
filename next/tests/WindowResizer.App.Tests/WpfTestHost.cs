using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace WindowResizer.App.Tests;

/// <summary>
/// WPF 컨트롤을 만드는 시험이 함께 쓰는 STA 스레드 하나. 앱 자원(<c>App.xaml</c>)을 여기서 한 번만 올린다.
///
/// Application 은 프로세스에 하나뿐이고 만든 스레드에 묶인다. 시험 클래스마다 따로 만들면 먼저 돈 쪽만 자원을 갖거나
/// (단독 실행 실패) 동시에 만들다 죽는다. 그래서 WPF 시험은 모두 <see cref="Run"/> 으로 이 스레드에서 차례로 돈다.
///
/// 앱의 <c>OnStartup</c>(실제 설정 읽기, 중복 실행 알림, 창 띄우기)은 절대 돌지 않는다: Application 생성자가 예약하는
/// 시작 작업을 그 자리에서 취소하고, 이 스레드는 메시지 루프도 돌리지 않는다.
/// </summary>
internal static class WpfTestHost
{
    private static readonly BlockingCollection<Action> Work = new();
    private static readonly Lazy<Thread> Worker = new(StartWorker);

    public static void Run(Action test)
    {
        _ = Worker.Value;
        ExceptionDispatchInfo? failure = null;
        using var done = new ManualResetEventSlim();
        Work.Add(() =>
        {
            try
            {
                EnsureAppResources();
                test();
            }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { done.Set(); }
        });
        done.Wait();
        failure?.Throw();
    }

    private static Thread StartWorker()
    {
        var thread = new Thread(() =>
        {
            foreach (var action in Work.GetConsumingEnumerable()) action();
        }) { IsBackground = true, Name = "WpfTestHost" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }

    private static void EnsureAppResources()
    {
        if (System.Windows.Application.Current is not null) return;

        var hooks = Dispatcher.CurrentDispatcher.Hooks;
        var aborted = 0;
        DispatcherHookEventHandler abort = (_, e) => { if (e.Operation.Abort()) aborted++; };
        hooks.OperationPosted += abort;
        try
        {
            var app = new App();
            if (aborted == 0) throw new InvalidOperationException("앱 시작 작업을 취소하지 못했다 - 시험이 실제 앱을 켤 수 있어 멈춘다");
            app.InitializeComponent();
        }
        finally
        {
            hooks.OperationPosted -= abort;
        }
    }
}
