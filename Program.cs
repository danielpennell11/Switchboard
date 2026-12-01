using System;
using Velopack;

namespace Switchboard
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            // Must run first: lets the installer/updater/uninstaller call into Switchboard and exit straight away.
            VelopackApp.Build()
                .OnBeforeUninstallFastCallback(_ => App.RemoveLaunchAtLogin())
                .Run();

            var app = new App();
            app.InitializeComponent();
            app.Run();
        }
    }
}
