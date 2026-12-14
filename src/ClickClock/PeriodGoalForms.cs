using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace DualClock
{
    internal sealed class GoalMeter : Control
    {
        internal double Percent;
        internal GoalMeter() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Background);
            using(var track=new SolidBrush(Color.FromArgb(38,42,49))) e.Graphics.FillRectangle(track,0,0,Width,Height);
            using(var fill=new SolidBrush(Color.FromArgb(179,193,202)))
                e.Graphics.FillRectangle(fill,0,0,(float)(Width*Math.Min(100,Math.Max(0,Percent))/100),Height);
        }
    }

    internal sealed class PeriodGoalEditorForm : Form
    {
        private readonly TextBox nameInput=new TextBox();
        private readonly DateTimePicker start=new DateTimePicker(), end=new DateTimePicker();
        private readonly NumericUpDown hours=new NumericUpDown(),minutes=new NumericUpDown();
        private readonly Label error=new Label();
        private readonly PeriodGoal original;
        internal PeriodGoal Result { get; private set; }

        internal PeriodGoalEditorForm(PeriodGoal goal,int dpi)
        {
            original=goal.Copy(); float s=Math.Max(96,dpi)/96f;
            Text=Branding.Name+" · 设置长期目标";
            AutoScaleMode=AutoScaleMode.Dpi; AutoScaleDimensions=new SizeF(dpi,dpi);
            ClientSize=new Size((int)(440*s),(int)(390*s));
            BackColor=Palette.Background; ForeColor=Palette.Foreground;
            Font=new Font("Microsoft YaHei UI",12*s,FontStyle.Regular,GraphicsUnit.Pixel);
            FormBorderStyle=FormBorderStyle.FixedDialog; MinimizeBox=MaximizeBox=false;
            StartPosition=FormStartPosition.CenterParent; ShowInTaskbar=false;
            LabelAt("目标名称",22,18,396,22,s);
            nameInput.MaxLength=40; nameInput.Text=goal.Name; nameInput.AccessibleName="长期目标名称";
            Input(nameInput,22,47,396,28,s);
            LabelAt("开始日期（含当天）",22,92,190,22,s); LabelAt("结束日期（含当天）",230,92,188,22,s);
            foreach(var picker in new[] {start,end}) {picker.Format=DateTimePickerFormat.Custom;picker.CustomFormat="yyyy-MM-dd";}
            start.Value=DateTime.ParseExact(goal.StartDate,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            end.Value=DateTime.ParseExact(goal.EndDate,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            start.AccessibleName="开始日期";end.AccessibleName="结束日期";
            Input(start,22,121,188,28,s);Input(end,230,121,188,28,s);
            var week=ButtonAt("本周",22,163,68,s);var month=ButtonAt("本月",100,163,68,s);
            week.Click+=delegate
            {
                DateTime today=DateTime.Today;
                DateTime monday=today.AddDays(-(((int)today.DayOfWeek+6)%7));
                start.Value=monday;end.Value=monday.AddDays(6);
            };
            month.Click+=delegate { var first=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1); start.Value=first;end.Value=first.AddDays(DateTime.DaysInMonth(first.Year,first.Month)-1); };
            LabelAt("学习 / 工作目标",22,214,396,22,s);
            hours.Maximum=99999;minutes.Maximum=59;
            hours.Value=goal.TargetTicks/TimeSpan.TicksPerHour;
            minutes.Value=goal.TargetTicks/TimeSpan.TicksPerMinute%60;
            hours.AccessibleName="长期目标小时";minutes.AccessibleName="长期目标分钟";
            Input(hours,22,243,120,28,s);LabelAt("小时",150,246,42,22,s);
            Input(minutes,230,243,95,28,s);LabelAt("分钟",334,246,60,22,s);
            error.ForeColor=Palette.Muted;BoundsAt(error,22,286,396,32,s);Controls.Add(error);
            error.Text="统计已有每日历史；日期范围包含首尾两天。";
            var cancel=ButtonAt("取消",230,335,84,s);cancel.DialogResult=DialogResult.Cancel;
            var save=ButtonAt("保存",324,335,94,s);save.Primary=true;
            save.Click+=delegate { AcceptInput(); };
            AcceptButton=save;CancelButton=cancel;
        }
        private void AcceptInput()
        {
            var candidate=original.Copy();candidate.Name=nameInput.Text.Trim();
            candidate.StartDate=PeriodGoal.DateKey(start.Value);candidate.EndDate=PeriodGoal.DateKey(end.Value);
            candidate.TargetTicks=((long)hours.Value*60+(long)minutes.Value)*TimeSpan.TicksPerMinute;
            if(string.IsNullOrWhiteSpace(candidate.Name)) {error.Text="请输入目标名称（1–40 个字符）。";return;}
            if(start.Value.Date>end.Value.Date) {error.Text="开始日期不能晚于结束日期。";return;}
            if(!PeriodGoal.Valid(candidate)) {error.Text="目标时长至少 1 分钟，最多 99999 小时 59 分钟。";return;}
            Result=candidate;DialogResult=DialogResult.OK;
        }
        private static void BoundsAt(Control control,int x,int y,int w,int h,float s)
        {control.SetBounds((int)(x*s),(int)(y*s),(int)(w*s),(int)(h*s));}
        private void Input(Control control,int x,int y,int w,int h,float s)
        {
            control.BackColor=Color.FromArgb(24,27,32);control.ForeColor=Palette.Foreground;
            BoundsAt(control,x,y,w,h,s);Controls.Add(control);
        }
        private void LabelAt(string text,int x,int y,int w,int h,float s)
        {var label=new Label {Text=text,ForeColor=Palette.Muted};BoundsAt(label,x,y,w,h,s);Controls.Add(label);}
        private SoftButton ButtonAt(string text,int x,int y,int w,float s)
        {var button=new SoftButton {Text=text,ScaleFactor=s};BoundsAt(button,x,y,w,34,s);Controls.Add(button);return button;}
        protected override void OnHandleCreated(EventArgs e) {base.OnHandleCreated(e);Native.DarkTitle(Handle);}
        protected override void Dispose(bool disposing) {if(disposing) Font.Dispose();base.Dispose(disposing);}
    }

    internal sealed class PeriodGoalsForm : Form
    {
        private readonly ClockEngine engine;
        private readonly Action<AppState> persist;
        private readonly int initialDpi;
        private readonly DataGridView grid=new DataGridView();
        private readonly Label heading=new Label(),totals=new Label(),detail=new Label();
        private readonly GoalMeter meter=new GoalMeter();
        private readonly SoftButton edit=new SoftButton(),delete=new SoftButton();
        private readonly System.Windows.Forms.Timer refresh=new System.Windows.Forms.Timer();

        internal PeriodGoalsForm(ClockEngine engine,int dpi,Action<AppState> persist)
        {
            this.engine=engine;this.persist=persist;initialDpi=dpi;float s=dpi/96f;
            Text=Branding.Name+" · 长期目标";
            AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(dpi,dpi);
            Size=new Size((int)(820*s),(int)(560*s));MinimumSize=new Size((int)(680*s),(int)(460*s));
            StartPosition=FormStartPosition.CenterParent;BackColor=Palette.Background;ForeColor=Palette.Foreground;
            Font=new Font("Microsoft YaHei UI",12*s,FontStyle.Regular,GraphicsUnit.Pixel);
            var top=new Panel {Dock=DockStyle.Top,Height=(int)(65*s)};
            heading.Text="长期目标";heading.ForeColor=Palette.Foreground;
            heading.SetBounds((int)(20*s),(int)(18*s),(int)(160*s),(int)(30*s));top.Controls.Add(heading);
            var add=Tool("新增",s);add.Primary=true;
            edit.Text="编辑";delete.Text="删除";
            foreach(var b in new[] {add,edit,delete})
            {b.ScaleFactor=s;b.Dock=DockStyle.Right;b.Width=(int)(74*s);top.Controls.Add(b);}
            top.Padding=new Padding(0,(int)(14*s),(int)(20*s),(int)(14*s));
            add.Click+=delegate {EditGoal(null);};edit.Click+=delegate {EditGoal(SelectedGoal);};
            delete.Click+=delegate {DeleteSelected();};
            var bottom=new Panel {Dock=DockStyle.Bottom,Height=(int)(143*s)};
            foreach(var label in new[] {totals,detail}) {label.ForeColor=Palette.Foreground;label.AutoEllipsis=true;bottom.Controls.Add(label);}
            bottom.Controls.Add(meter);
            var note=new Label {Text="按每日历史汇总，包含首尾两天；删除历史会减少累计，重置主计时不影响。",ForeColor=Palette.Muted,AutoEllipsis=true};
            bottom.Controls.Add(note);
            bottom.Resize+=delegate
            {
                int margin=(int)(20*s),width=Math.Max(1,bottom.ClientSize.Width-2*margin);
                totals.SetBounds(margin,(int)(16*s),width,(int)(25*s));
                detail.SetBounds(margin,(int)(48*s),width,(int)(25*s));
                meter.SetBounds(margin,(int)(86*s),width,(int)(5*s));
                note.SetBounds(margin,(int)(107*s),width,(int)(25*s));
            };
            grid.Dock=DockStyle.Fill;grid.ReadOnly=true;grid.AllowUserToAddRows=grid.AllowUserToDeleteRows=false;
            grid.RowHeadersVisible=false;grid.MultiSelect=false;grid.AllowUserToResizeRows=false;
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.BorderStyle=BorderStyle.None;
            grid.BackgroundColor=Palette.Background;grid.GridColor=Color.FromArgb(34,38,44);grid.EnableHeadersVisualStyles=false;
            grid.DefaultCellStyle.BackColor=Palette.Background;grid.DefaultCellStyle.ForeColor=Palette.Foreground;
            grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(42,46,54);grid.DefaultCellStyle.SelectionForeColor=Color.White;
            grid.DefaultCellStyle.Padding=new Padding((int)(8*s),0,0,0);
            grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(23,25,30);
            grid.ColumnHeadersDefaultCellStyle.ForeColor=Palette.Muted;
            grid.ColumnHeadersHeight=(int)(36*s);grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.RowTemplate.Height=(int)(40*s);grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
            string[] names={"名称","日期范围","累计学习","目标时长","状态"};
            int[] widths={105,190,104,104,112};
            for(int i=0;i<names.Length;i++) grid.Columns.Add(new DataGridViewTextBoxColumn {
                HeaderText=names[i],Name=names[i],MinimumWidth=(int)(widths[i]*s),
                AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,FillWeight=widths[i],SortMode=DataGridViewColumnSortMode.NotSortable });
            grid.SelectionChanged+=delegate {UpdateDetail();};
            grid.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e) {if(e.RowIndex>=0) EditGoal(SelectedGoal);};
            Controls.Add(grid);Controls.Add(bottom);Controls.Add(top);
            RefreshRows(null);
            refresh.Interval=1000;refresh.Tick+=delegate {RefreshRows(null);};refresh.Start();
        }
        private static SoftButton Tool(string text,float s) {return new SoftButton {Text=text,ScaleFactor=s};}
        private string SelectedId {get {return grid.SelectedRows.Count==1 ? grid.SelectedRows[0].Tag as string : null;}}
        private PeriodGoal SelectedGoal {get {string id=SelectedId;return engine.State.PeriodGoals.FirstOrDefault(g=>g.Id==id);}}
        private void RefreshRows(string select)
        {
            engine.Tick();
            string selected=select??SelectedId;
            int top=grid.FirstDisplayedScrollingRowIndex;
            string topId=top>=0 && top<grid.Rows.Count ? grid.Rows[top].Tag as string : null;
            bool changed=!engine.State.PeriodGoals.Select(g=>g.Id).SequenceEqual(grid.Rows.Cast<DataGridViewRow>().Select(r=>r.Tag as string));
            if(changed)
            {
                grid.Rows.Clear();
                foreach(var goal in engine.State.PeriodGoals) {int index=grid.Rows.Add();grid.Rows[index].Tag=goal.Id;}
            }
            for(int i=0;i<engine.State.PeriodGoals.Count;i++)
            {
                var goal=engine.State.PeriodGoals[i];var p=PeriodProgress.Calculate(engine.State,goal,engine.Today);
                object[] values={goal.Name,goal.StartDate+" — "+goal.EndDate,ClockEngine.Format(p.StudyTicks),ClockEngine.Format(goal.TargetTicks),p.Status};
                for(int j=0;j<values.Length;j++) if(!object.Equals(grid.Rows[i].Cells[j].Value,values[j])) grid.Rows[i].Cells[j].Value=values[j];
            }
            if(changed || select!=null)
            {
                grid.ClearSelection();grid.CurrentCell=null;
                foreach(DataGridViewRow row in grid.Rows)
                    if((string)row.Tag==selected) {grid.CurrentCell=row.Cells[0];row.Selected=true;break;}
                foreach(DataGridViewRow row in grid.Rows)
                    if((string)row.Tag==topId) {grid.FirstDisplayedScrollingRowIndex=row.Index;break;}
            }
            heading.Text="长期目标 · "+engine.State.PeriodGoals.Count;
            UpdateDetail();
        }
        private void UpdateDetail()
        {
            var goal=SelectedGoal;edit.Enabled=delete.Enabled=goal!=null;
            if(goal==null)
            {totals.Text=grid.Rows.Count==0 ? "还没有长期目标，点击“新增”创建一个。" : "选中一个目标查看进度。";detail.Text="";meter.Percent=0;meter.Invalidate();return;}
            var p=PeriodProgress.Calculate(engine.State,goal,engine.Today);
            totals.Text="累计  "+ClockEngine.Format(p.StudyTicks)+"     /     目标  "+ClockEngine.Format(goal.TargetTicks);
            detail.Text=p.Status+"   ·   "+p.Percent.ToString("0.0",CultureInfo.InvariantCulture)+"%   ·   "+
                (p.Reached ? "超出 " : "还差 ")+ClockEngine.Format(p.Difference);
            meter.Percent=p.Percent;meter.Invalidate();
        }
        private int CurrentDpi
        {get {try {return Math.Max(96,(int)Native.GetDpiForWindow(Handle));} catch(EntryPointNotFoundException) {return initialDpi;}}}
        private void EditGoal(PeriodGoal goal)
        {
            var candidate=goal==null ? PeriodGoal.New(DateTime.ParseExact(engine.Today,"yyyy-MM-dd",CultureInfo.InvariantCulture)) : goal.Copy();
            using(var dialog=new PeriodGoalEditorForm(candidate,CurrentDpi))
            {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                try {engine.SavePeriodGoal(dialog.Result,persist);RefreshRows(dialog.Result.Id);}
                catch(Exception e) {if(!StateStore.Recoverable(e)) throw;SaveError();}
            }
        }
        private void DeleteSelected()
        {
            var goal=SelectedGoal;if(goal==null) return;
            if(!ConfirmForm.Ask(this,"删除长期目标？",goal.Name+"\n仅删除该目标设置，学习历史和计时保持不变。",CurrentDpi,"删除")) return;
            try {engine.DeletePeriodGoal(goal.Id,persist);RefreshRows(null);}
            catch(Exception e) {if(!StateStore.Recoverable(e)) throw;SaveError();}
        }
        private void SaveError()
        {RefreshRows(null);MessageBox.Show(this,"保存失败，已恢复原设置。请检查磁盘空间和数据目录权限。",Branding.Name);}
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {if(keys==Keys.Escape) {Close();return true;}return base.ProcessCmdKey(ref msg,keys);}
        protected override void OnHandleCreated(EventArgs e) {base.OnHandleCreated(e);Native.DarkTitle(Handle);}
        protected override void Dispose(bool disposing)
        {if(disposing) {refresh.Dispose();Font.Dispose();}base.Dispose(disposing);}
    }
}
