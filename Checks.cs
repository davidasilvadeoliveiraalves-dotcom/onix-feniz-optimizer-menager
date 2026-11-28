using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Collections.Generic;

namespace Onix;

internal static class Checks
{
    public static int Run(string report)
    {
        var results=new List<string>();
        void Check(bool ok,string text) { if(!ok) throw new Exception(text); results.Add("OK  "+text); }
        string dir=Directory.CreateTempSubdirectory("onix-teste-").FullName;
        var children=new List<Process>();
        var engine=new Engine(results.Add);
        try
        {
            DateTime now=DateTime.UtcNow;
            var settings=new Settings {AvailableMiB=2,StandbyMiB=2};
            const int limit=2*1048576;
            Check(!settings.Due(1,limit+1,now),"Automação desligada por padrão");
            settings.Automatic=true;
            Check(!settings.Due(limit,limit+1,now) && !settings.Due(1,limit,now),"Os dois limites são estritos");
            Check(!settings.Due(-1,limit+1,now) && !settings.Due(1,-1,now),"Amostra indisponível bloqueia a limpeza");
            Check(settings.Due(1,limit+1,now),"As duas condições juntas ativam a limpeza");
            settings.LastAttemptUtc=now.AddMinutes(-5);
            Check(settings.Due(1,limit+1,now) && !settings.Due(1,limit+1,now.AddSeconds(-1)),"Intervalo de cinco minutos");
            settings.Paused=true;
            Check(!settings.Due(1,limit+1,now),"Pausa bloqueia limpeza automática");
            Check(PanelWindow.CleanError(new Win32Exception(1223)).Contains("cancelada"),"Recusa da elevação identificada");
            string Copy(string sub)
            {
                string dest=Path.Combine(Directory.CreateDirectory(Path.Combine(dir,sub)).FullName,"onix-teste.exe");
                File.Copy(Path.Combine(Environment.SystemDirectory,"cmd.exe"),dest);
                return dest;
            }
            Process Start(string exe)
            {
                var p=Process.Start(new ProcessStartInfo(exe,"/d /q") {UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true});
                children.Add(p); return p;
            }
            string a=Copy("a"), b=Copy("b");
            var first=Start(a); var other=Start(b);
            var orig=first.PriorityClass; long mask=first.ProcessorAffinity.ToInt64();
            var desired=orig==ProcessPriorityClass.BelowNormal?ProcessPriorityClass.Normal:ProcessPriorityClass.BelowNormal;
            var rule=new Rule(a,desired,mask & -mask);
            var otherPriority=other.PriorityClass; var otherMask=other.ProcessorAffinity;
            engine.Tick([rule],true); first.Refresh(); Check(first.PriorityClass==orig,"Pausa bloqueia aplicação de regra");
            engine.Tick([rule],false); first.Refresh(); other.Refresh();
            Check(first.PriorityClass==desired && first.ProcessorAffinity.ToInt64()==rule.Mask,"Prioridade e afinidade aplicadas");
            Check(other.PriorityClass==otherPriority && other.ProcessorAffinity==otherMask,"Executável homônimo preservado");
            first.StandardInput.Close(); first.WaitForExit();
            var reopened=Start(a); var originalPriority=reopened.PriorityClass; var originalMask=reopened.ProcessorAffinity;
            engine.Tick([rule],false); reopened.Refresh();
            Check(reopened.PriorityClass==desired && reopened.ProcessorAffinity.ToInt64()==rule.Mask,"Regra reaplicada após reabertura");
            engine.Tick([],false); reopened.Refresh();
            Check(reopened.PriorityClass==originalPriority && reopened.ProcessorAffinity==originalMask,"Remoção restaura os dois valores");
            using var native=new Native(); native.Cpu(); Thread.Sleep(200);
            var mem=native.ReadMemory(); var cpu=native.Cpu();
            Check(cpu>=0 && cpu<=100 && mem.available>0 && mem.standby>=0,$"Métricas nativas: CPU {cpu:F1}%, RAM disponível {mem.available}, em espera {mem.standby} bytes");
            ApplicationConfiguration.Initialize();
            using var panel=new PanelWindow(new Settings {Paused=true});
            panel.Show();
            System.Windows.Forms.Application.DoEvents();
            Check(panel.Visible && panel.Controls.OfType<System.Windows.Forms.TabControl>().Single().TabPages.Count==4,"Painel e quatro abas abriram no Windows");
            panel.Close();
            return 0;
        }
        catch(Exception ex) {results.Add("FALHA  "+ex); return 1;}
        finally
        {
            engine.RestoreAll();
            foreach(var child in children) {if(!child.HasExited){child.StandardInput.Close();child.WaitForExit();}child.Dispose();}
            Directory.Delete(dir,true); File.WriteAllLines(report,results);
        }
    }
}
