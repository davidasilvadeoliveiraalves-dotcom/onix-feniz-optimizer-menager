using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Onix;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--limpar-espera"]) return Native.Purge();
        if (args is ["--autoteste",var report]) return Checks.Run(report);
        ApplicationConfiguration.Initialize();
        using var mutex=new Mutex(true,@"Local\OnixFenizOptimizerMenager",out bool first);
        if (!first) { MessageBox.Show("O Onix já está aberto. Consulte a bandeja do Windows."); return 0; }
        try { Application.Run(new PanelWindow(Settings.Load())); return 0; }
        catch(Exception e) { MessageBox.Show(e.Message,"Falha ao abrir o Onix"); return 1; }
    }
}
