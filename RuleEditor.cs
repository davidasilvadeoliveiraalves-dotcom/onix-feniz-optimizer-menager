using System;
using System.Diagnostics;
using System.Linq;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Onix;

internal sealed class RuleEditor : Form
{
    [DllImport("kernel32")] private static extern ushort GetActiveProcessorGroupCount();
    [DllImport("kernel32")] private static extern uint GetActiveProcessorCount(ushort group);
    public Rule Result {get;private set;}
    public RuleEditor(string path, Rule old)
    {
        Text="Regra de processo"; Size=new Size(540,480); MinimumSize=new Size(420,380);
        StartPosition=FormStartPosition.CenterParent;
        var box=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=6};
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<6;i++) box.RowStyles.Add(i==4?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.AutoSize));
        box.Controls.Add(new TextBox {Text=path,ReadOnly=true,Dock=DockStyle.Fill});
        box.Controls.Add(new Label {Text="Prioridade",AutoSize=true});
        var options=new[]{ProcessPriorityClass.Idle,ProcessPriorityClass.BelowNormal,ProcessPriorityClass.Normal,ProcessPriorityClass.AboveNormal,ProcessPriorityClass.High};
        var priority=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
        priority.Items.AddRange(["Baixa","Abaixo do normal","Normal","Acima do normal","Alta"]);
        priority.SelectedIndex=Array.IndexOf(options,old?.Priority??ProcessPriorityClass.Normal);
        box.Controls.Add(priority); box.Controls.Add(new Label {Text="Processadores lógicos permitidos",AutoSize=true});
        var cores=new CheckedListBox {Dock=DockStyle.Fill,CheckOnClick=true};
        for(int i=0;i<(int)GetActiveProcessorCount(0);i++) cores.Items.Add($"CPU {i}",old==null || (old.Mask & (1L<<i))!=0);
        box.Controls.Add(cores);
        var save=new Button {Text="Salvar regra",AutoSize=true};
        save.Click+=(_,_)=>{
            long mask=0; foreach(int i in cores.CheckedIndices) mask|=1L<<i;
            if(mask==0) {MessageBox.Show(this,"Selecione ao menos uma CPU.");return;}
            Result=new Rule(path,options[priority.SelectedIndex],mask); DialogResult=DialogResult.OK;
        };
        if(GetActiveProcessorGroupCount()>1)
        {
            save.Enabled=false; box.Controls.Add(new Label {Text="Afinidade indisponível em sistemas com múltiplos grupos de processadores.",AutoSize=true});
        }
        else box.Controls.Add(save);
        Controls.Add(box);
    }
}
