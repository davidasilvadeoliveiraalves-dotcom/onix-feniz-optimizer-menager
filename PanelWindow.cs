using System;
using System.IO;
using System.Data;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Onix;

internal sealed class PanelWindow : Form
{
    private readonly Settings config;
    private readonly Engine engine;
    private readonly Native native=new();
    private readonly Label metrics=new() { AutoSize=true, Padding=new Padding(8), Font=new Font("Segoe UI",12) };
    private readonly Label status=new() { AutoEllipsis=true, Dock=DockStyle.Bottom, Height=28, Padding=new Padding(8,3,0,0) };
    private readonly DataGridView grid=new() { Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill };
    private readonly DataTable table=new();
    private readonly ListBox rules=new() { Dock=DockStyle.Fill,HorizontalScrollbar=true };
    private readonly ListBox history=new() { Dock=DockStyle.Fill,HorizontalScrollbar=true };
    private readonly CheckBox pause=new() {Text="Pausar automações",AutoSize=true};
    private readonly CheckBox automatic=new() {Text="Limpeza automática",AutoSize=true};
    private readonly NumericUpDown available=Limit(), standby=Limit();
    private readonly NotifyIcon tray=new() {Icon=SystemIcons.Application,Text="Onix Feniz Optimizer/Menager"};
    private readonly System.Windows.Forms.Timer timer=new() {Interval=2000};
    private Dictionary<int,(long start,double cpu)> baseline=new();
    private long sampleTime;
    private bool cleaning;
    private readonly string journal=Path.Combine(Settings.Folder,"historico.log");
    private static NumericUpDown Limit() => new() { Minimum=1,Maximum=1048576,Width=92 };
    private static Button Button(string text,Action action)
    {
        var b=new Button {Text=text,AutoSize=true};
        b.Click+=(_,_)=>action();
        return b;
    }
    private static FlowLayoutPanel Bar() => new() {Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(6)};
    private static Label Caption(string text) => new() {Text=text,AutoSize=true,Margin=new Padding(8,6,4,4)};
    public PanelWindow(Settings settings)
    {
        config=settings;
        engine=new Engine(Log);
        Text="Onix Feniz Optimizer/Menager";
        MinimumSize=new Size(700,430); Size=new Size(950,620);
        StartPosition=FormStartPosition.CenterScreen;
        var tabs=new TabControl {Dock=DockStyle.Fill};
        var processes=new TabPage("Processos"); var ruleTab=new TabPage("Regras"); var memory=new TabPage("Memória"); var logs=new TabPage("Histórico");
        tabs.TabPages.AddRange([processes,ruleTab,memory,logs]);
        table.Columns.Add("PID",typeof(int)); table.Columns.Add("Processo"); table.Columns.Add("CPU (%)",typeof(double)); table.Columns.Add("RAM (MiB)",typeof(double));
        table.DefaultView.Sort="[RAM (MiB)] DESC"; grid.DataSource=table.DefaultView;
        var processBar=Bar(); processBar.Controls.Add(Button("Criar regra para o processo",FromSelection));
        processes.Controls.Add(grid); processes.Controls.Add(processBar);
        var ruleBar=Bar();
        ruleBar.Controls.Add(Button("Escolher executável…",()=>{
            using var f=new OpenFileDialog {Filter="Executáveis (*.exe)|*.exe"};
            if(f.ShowDialog(this)==DialogResult.OK) Edit(f.FileName);
        }));
        ruleBar.Controls.Add(Button("Editar",()=>{if(rules.SelectedItem is Rule r) Edit(r.Path);}));
        ruleBar.Controls.Add(Button("Remover e restaurar",()=>{if(rules.SelectedItem is Rule r) { config.Rules.Remove(r); ChangedRules(); }}));
        ruleTab.Controls.Add(rules); ruleTab.Controls.Add(ruleBar);
        var memBar=Bar(); memBar.FlowDirection=FlowDirection.TopDown;
        available.Value=config.AvailableMiB; standby.Value=config.StandbyMiB; automatic.Checked=config.Automatic; pause.Checked=config.Paused;
        memBar.Controls.Add(Button("Limpar memória em espera agora…",()=>Clean(false)));
        memBar.Controls.Add(automatic);
        memBar.Controls.Add(Caption("Quando a RAM disponível estiver abaixo de (MiB)")); memBar.Controls.Add(available);
        memBar.Controls.Add(Caption("E a memória em espera estiver acima de (MiB)")); memBar.Controls.Add(standby);
        memBar.Controls.Add(Caption("Intervalo mínimo entre tentativas automáticas: 5 minutos."));
        memory.Controls.Add(memBar); logs.Controls.Add(history);
        var top=Bar(); top.Controls.Add(metrics); top.Controls.Add(pause);
        Controls.Add(tabs); Controls.Add(top); Controls.Add(status);
        foreach(var r in config.Rules) rules.Items.Add(r);
        void SaveOptions(object sender,EventArgs args)
        {
            config.AvailableMiB=(int)available.Value; config.StandbyMiB=(int)standby.Value;
            config.Automatic=automatic.Checked; config.Paused=pause.Checked; Save();
        }
        available.ValueChanged+=SaveOptions; standby.ValueChanged+=SaveOptions; automatic.CheckedChanged+=SaveOptions; pause.CheckedChanged+=SaveOptions;
        if (File.Exists(journal)) foreach(var line in File.ReadLines(journal).TakeLast(500).Reverse()) history.Items.Add(line);
        var menu=new ContextMenuStrip();
        menu.Items.Add("Abrir painel",null,(_,_)=>OpenPanel());
        menu.Items.Add("Pausar / retomar automações",null,(_,_)=>pause.Checked=!pause.Checked);
        menu.Items.Add("Sair",null,(_,_)=>Close());
        tray.ContextMenuStrip=menu; tray.DoubleClick+=(_,_)=>OpenPanel(); tray.Visible=true;
        Resize+=(_,_)=>{if(WindowState==FormWindowState.Minimized) Hide();};
        timer.Tick+=(_,_)=>RefreshPanel(); Shown+=(_,_)=>{ RefreshPanel(); timer.Start(); };
        FormClosing+=(_,e)=>{if(cleaning && e.CloseReason==CloseReason.UserClosing) {e.Cancel=true; status.Text="Aguarde o término da limpeza."; }};
        FormClosed+=(_,_)=>{timer.Stop(); timer.Dispose(); engine.RestoreAll(); tray.Dispose(); menu.Dispose(); native.Dispose();};
    }
    private void OpenPanel() { Show(); WindowState=FormWindowState.Normal; Activate(); }
    private bool Save()
    {
        try {config.Save(); return true;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) {Log("Salvar preferências: "+e.Message); return false;}
    }
    private void Log(string message)
    {
        var line=$"{DateTime.Now:dd/MM/yyyy HH:mm:ss}  {message}";
        status.Text=message; history.Items.Insert(0,line);
        if(history.Items.Count>500) history.Items.RemoveAt(500);
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            if(File.Exists(journal) && new FileInfo(journal).Length>1048576) File.Move(journal,journal+".1",true);
            File.AppendAllText(journal,line+Environment.NewLine);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) {status.Text=message+" | Salvar histórico: "+e.Message;}
    }
    private void ChangedRules()
    {
        Save(); rules.Items.Clear(); foreach(var r in config.Rules) rules.Items.Add(r);
        engine.Tick(config.Rules,config.Paused);
    }
    private void FromSelection()
    {
        if(grid.CurrentRow==null) return;
        try
        {
            int id=(int)grid.CurrentRow.Cells["PID"].Value;
            using var p=Process.GetProcessById(id);
            if (!baseline.TryGetValue(id,out var sampled) || p.StartTime.ToFileTimeUtc()!=sampled.start) {Log("O processo selecionado terminou.");return;}
            Edit(p.MainModule.FileName);
        }
        catch(Exception e) when(Engine.Expected(e)) { Log("Identificar executável: "+e.Message); }
    }
    private void Edit(string path)
    {
        var old=config.Rules.FirstOrDefault(r=>StringComparer.OrdinalIgnoreCase.Equals(r.Path,path));
        using var editor=new RuleEditor(path,old);
        if(editor.ShowDialog(this)!=DialogResult.OK) return;
        if(old!=null) config.Rules.Remove(old);
        config.Rules.Add(editor.Result); ChangedRules();
    }
    private static string MiB(long bytes) => bytes<0 ? "indisponível" : $"{bytes/1048576d:N0} MiB";
    private void RefreshPanel()
    {
        var mem=native.ReadMemory(); double cpu=native.Cpu();
        metrics.Text=$"CPU  {(cpu<0 ? "…" : cpu.ToString("N0")+"%")}     RAM disponível  {MiB(mem.available)}     Em espera  {MiB(mem.standby)}";
        engine.Tick(config.Rules,config.Paused);
        if(Visible) SampleProcesses();
        if(config.Due(mem.available,mem.standby,DateTime.UtcNow)) Clean(true);
    }
    private void SampleProcesses()
    {
        int? selected=grid.CurrentRow?.Cells["PID"].Value as int?;
        long now=Stopwatch.GetTimestamp();
        double elapsed=Stopwatch.GetElapsedTime(sampleTime,now).TotalSeconds;
        var next=new Dictionary<int,(long,double)>();
        table.BeginLoadData(); table.Clear();
        foreach(var p in Process.GetProcesses()) using(p)
        {
            if(p.Id==0) continue;
            try
            {
                string name=p.ProcessName; double ram=p.WorkingSet64/1048576d;
                object load=DBNull.Value;
                try
                {
                    long start=p.StartTime.ToFileTimeUtc(); double used=p.TotalProcessorTime.TotalSeconds;
                    if(baseline.TryGetValue(p.Id,out var old) && start==old.start && elapsed>0)
                        load=Math.Round(Math.Clamp((used-old.cpu)*100/elapsed/Environment.ProcessorCount,0,100),1);
                    next[p.Id]=(start,used);
                }
                catch(Exception e) when(Engine.Expected(e)) {}
                table.Rows.Add(p.Id,name,load,Math.Round(ram,1));
            }
            catch(Exception e) when(Engine.Expected(e)) {}
        }
        table.EndLoadData(); baseline=next; sampleTime=now;
        if(selected.HasValue) foreach(DataGridViewRow row in grid.Rows)
            if(Equals(row.Cells["PID"].Value,selected.Value)) {grid.CurrentCell=row.Cells[0];break;}
    }
    private async void Clean(bool auto)
    {
        if(cleaning) return;
        cleaning=true;
        try
        {
            if(auto) { config.LastAttemptUtc=DateTime.UtcNow; if(!Save()) {automatic.Checked=false; return;} }
            var before=native.ReadMemory();
            var info=new ProcessStartInfo(Environment.ProcessPath,"--limpar-espera") {UseShellExecute=true,Verb="runas"};
            using var child=Process.Start(info);
            await child.WaitForExitAsync();
            if(child.ExitCode!=0) throw new Win32Exception(child.ExitCode);
            var after=native.ReadMemory();
            Log($"Limpeza {(auto?"automática":"manual")}. Em espera: {MiB(before.standby)} → {MiB(after.standby)}. Disponível: {MiB(before.available)} → {MiB(after.available)}.");
        }
        catch(Exception e) when(Engine.Expected(e))
        {
            if(auto) automatic.Checked=false;
            Log(CleanError(e)+(auto?" Limpeza automática desligada.":""));
        }
        finally {cleaning=false;}
    }
    internal static string CleanError(Exception e) => e is Win32Exception {NativeErrorCode:1223} ? "Limpeza cancelada na solicitação de administrador." : "Falha ao limpar memória: "+e.Message;
}

