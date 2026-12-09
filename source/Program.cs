using System;
using System.Threading;
using System.Windows.Forms;

namespace OneNotePenWheel;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "OneNotePenWheel.Single", out bool first);
        var signal = new EventWaitHandle(
            false, EventResetMode.AutoReset, "OneNotePenWheel.Show");

        if (!first)
        {
            signal.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new Host(signal));
    }
}
