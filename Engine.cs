using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

namespace Onix;

internal sealed record Rule(string Path, ProcessPriorityClass Priority, long Mask)
{
    public override string ToString() => $"{Path}   ·   {Priority}   ·   0x{Mask:X}";
}
internal sealed class Settings
{
    public List<Rule> Rules { get; set; } = new();
    public int AvailableMiB { get; set; } = 1024;
    public int StandbyMiB { get; set; } = 1024;
    public bool Automatic { get; set; }
    public bool Paused { get; set; }
    public DateTime LastAttemptUtc { get; set; }
    public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OnixFeniz");
    private static readonly string FileName=Path.Combine(Folder,"preferencias.json");
    public static Settings Load()
    {
        if (!File.Exists(FileName)) return new();
        var s=JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName)) ?? throw new InvalidDataException("Preferências vazias.");
        if (s.Rules==null || s.AvailableMiB<1 || s.AvailableMiB>1048576 || s.StandbyMiB<1 || s.StandbyMiB>1048576 ||
            s.Rules.Any(r=>r==null || !Path.IsPathFullyQualified(r.Path) || r.Mask==0 || !Enum.IsDefined(r.Priority) || r.Priority==ProcessPriorityClass.RealTime))
            throw new InvalidDataException("Preferências inválidas.");
        return s;
    }
    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FileName+".tmp",JsonSerializer.Serialize(this,new JsonSerializerOptions {WriteIndented=true}));
        File.Move(FileName+".tmp",FileName,true);
    }
    public bool Due(long available,long standby,DateTime now) =>
        Automatic && !Paused && available>=0 && available < AvailableMiB*1048576L &&
        standby > StandbyMiB*1048576L && now-LastAttemptUtc>=TimeSpan.FromMinutes(5);
}
internal sealed class Engine(Action<string> log)
{
    private sealed record Original(Process Instance,string Path, ProcessPriorityClass Priority,IntPtr Mask);
    private readonly Dictionary<int,Original> originals=new();
    private readonly HashSet<string> errors=new();
    internal static bool Expected(Exception ex) => ex is Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException or ArgumentException;
    private void Error(string message) { if (errors.Add(message)) log(message); }
    public void Tick(IEnumerable<Rule> rules, bool paused)
    {
        foreach (var pair in originals.ToArray())
        {
            if (pair.Value.Instance.HasExited) Forget(pair.Key);
            else if (!rules.Any(r=>StringComparer.OrdinalIgnoreCase.Equals(r.Path,pair.Value.Path))) Restore(pair.Key);
        }
        if (paused) return;
        foreach (var rule in rules)
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(rule.Path)))
        {
            bool retained=false;
            try
            {
                if (p.Id==Environment.ProcessId || !StringComparer.OrdinalIgnoreCase.Equals(p.MainModule?.FileName,rule.Path)) continue;
                if (!originals.TryGetValue(p.Id,out var original))
                {
                    // Keep a handle to this exact instance throughout its managed lifetime.
                    _=p.Handle;
                    original=new Original(p,rule.Path,p.PriorityClass,p.ProcessorAffinity);
                    originals.Add(p.Id,original);
                    retained=true;
                }
                var instance=original.Instance;
                instance.Refresh();
                if (instance.PriorityClass==rule.Priority && instance.ProcessorAffinity.ToInt64()==rule.Mask) continue;
                instance.ProcessorAffinity=new IntPtr(rule.Mask);
                instance.PriorityClass=rule.Priority;
                log($"Regra aplicada a {rule.Path} (PID {p.Id}).");
            }
            catch(Exception ex) when(Expected(ex)) { Error($"Aplicar regra a {rule.Path} (PID {p.Id}): {ex.Message}"); }
            finally { if (!retained) p.Dispose(); }
        }
    }
    private void Forget(int pid) { originals[pid].Instance.Dispose(); originals.Remove(pid); }
    private void Restore(int pid)
    {
        var old=originals[pid];
        try
        {
            if (!old.Instance.HasExited)
            {
                old.Instance.ProcessorAffinity=old.Mask;
                old.Instance.PriorityClass=old.Priority;
                log($"Valores restaurados para {old.Path} (PID {pid}).");
            }
            Forget(pid);
        }
        catch(Exception ex) when(Expected(ex)) { Error($"Restaurar {old.Path} (PID {pid}): {ex.Message}"); }
    }
    public void RestoreAll() { foreach (int pid in originals.Keys.ToArray()) Restore(pid); }
}

