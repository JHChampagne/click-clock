using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace DualClock
{
    internal static partial class Tests
    {
        private static PeriodGoal MakePeriod(string start,string end,long minutes,string name="阶段目标")
        {var g=PeriodGoal.New(new DateTime(2026,12,14));g.StartDate=start;g.EndDate=end;g.TargetTicks=minutes*TimeSpan.TicksPerMinute;g.Name=name;return g;}
        private static void PeriodGoalTests(string root)
        {
            var clock=new FakeClock {UtcNow=new DateTime(2026,12,31,23,59,30,DateTimeKind.Utc)};
            var state=new AppState();var engine=new ClockEngine(state,clock,TimeZoneInfo.Utc);
            var store=new StateStore(Path.Combine(root,"period-goals"));
            Check(state.PeriodGoals.Count==0,"Legacy-compatible initial state has no long-term goals");
            var defaults=PeriodGoal.New(new DateTime(2026,2,12));
            Check(defaults.StartDate=="2026-02-01" && defaults.EndDate=="2026-02-28" && defaults.TargetTicks==40*TimeSpan.TicksPerHour,"Monthly default dates and forty-hour target");
            Check(PeriodGoal.New(new DateTime(2028,2,12)).EndDate=="2028-02-29","Leap-year default includes final day");
            var one=MakePeriod("2026-12-31","2027-01-01",1);
            engine.SavePeriodGoal(one,store.Save);
            Check(store.Load().PeriodGoals.Single().Id==one.Id && !state.Started,"Add goal immediately persists stable ID without starting timer");
            one.Name="external mutation";Check(state.PeriodGoals.Single().Name=="阶段目标","Saved goal is isolated from editor input object");
            engine.Switch();clock.Advance(60);engine.Tick();
            var p=PeriodProgress.Calculate(state,state.PeriodGoals.Single(),engine.Today);
            Check(p.StudyTicks==60*TimeSpan.TicksPerSecond && p.Percent==100 && p.Status=="已达成","Inclusive year-crossing goal reaches exact boundary");
            var last=MakePeriod("2026-12-31","2026-12-31",1,"最后一天");engine.SavePeriodGoal(last,store.Save);
            Check(PeriodProgress.Calculate(state,last,engine.Today).StudyTicks==30*TimeSpan.TicksPerSecond,"Single-day range includes only that local date");
            var future=MakePeriod("2027-02-01","2027-02-28",60);var past=MakePeriod("2020-01-01","2020-01-01",60);
            Check(PeriodProgress.Calculate(state,future,engine.Today).Status=="未开始" && PeriodProgress.Calculate(state,past,engine.Today).Status=="已结束未达成","Future and expired goals show distinct statuses");
            Check(PeriodProgress.Calculate(state,last,engine.Today).Status=="已结束未达成","Past unmet goal remains visible");
            var overlap=MakePeriod("2027-01-01","2027-01-31",120);engine.SavePeriodGoal(overlap,store.Save);
            Check(PeriodProgress.Calculate(state,overlap,engine.Today).StudyTicks==30*TimeSpan.TicksPerSecond,"Overlapping goal independently includes existing history");
            engine.Switch();clock.Advance(120);engine.Tick();
            Check(PeriodProgress.Calculate(state,overlap,engine.Today).StudyTicks==30*TimeSpan.TicksPerSecond,"Rest never adds learning progress");
            engine.Reset();Check(PeriodProgress.Calculate(state,state.PeriodGoals[0],engine.Today).Reached && state.GoalTicks==0,"Reset retains long-term progress without arming main fireworks");
            engine.Switch();clock.Advance(60);engine.Tick();
            p=PeriodProgress.Calculate(state,state.PeriodGoals[0],engine.Today);
            Check(p.Percent==200 && p.Difference==TimeSpan.TicksPerMinute && !engine.GoalReached,"Long-term overachievement preserves full percent and does not trigger main celebration");
            long switches=state.Days.Sum(d=>d.SwitchCount);var edited=state.PeriodGoals[0].Copy();edited.Name="  编辑后的目标  ";edited.TargetTicks=PeriodGoal.MaximumTicks;
            engine.SavePeriodGoal(edited,store.Save);
            Check(state.PeriodGoals[0].Name=="编辑后的目标" && state.PeriodGoals[0].TargetTicks==PeriodGoal.MaximumTicks && state.PeriodGoals.Count==3,"Edit trims name and supports maximum target while retaining ID");
            Check(PeriodProgress.Calculate(state,state.PeriodGoals[0],engine.Today).Status=="进行中","Raise target re-evaluates reached state");
            Check(state.Days.Sum(d=>d.SwitchCount)==switches,"Goal CRUD does not increment switches");
            foreach(var bad in new[] {MakePeriod("2027-01-02","2027-01-01",1),MakePeriod("2027-01-01","2027-01-02",0),MakePeriod("2027-01-01","2027-01-02",6000000),MakePeriod("2027-01-01","2027-01-02",1,new string('名',41)),MakePeriod("2027-01-01","2027-01-02",1," ")})
            {
                bool rejected=false;try {engine.SavePeriodGoal(bad,store.Save);}catch(ArgumentException) {rejected=true;}
                Check(rejected && state.PeriodGoals.Count==3,"Invalid period setting rejected without mutation");
            }
            var original=state.PeriodGoals[0];
            using(var locked=new FileStream(store.FilePath,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                var edit=original.Copy();edit.Name="不能保存";bool failed=false;
                try {engine.SavePeriodGoal(edit,store.Save);}catch(IOException) {failed=true;}
                Check(failed && object.ReferenceEquals(state.PeriodGoals[0],original),"Failed edit restores exact original goal");
                failed=false;try {engine.SavePeriodGoal(future,store.Save);}catch(IOException) {failed=true;}
                Check(failed && state.PeriodGoals.Count==3,"Failed add removes unsaved goal");
                failed=false;try {engine.DeletePeriodGoal(original.Id,store.Save);}catch(IOException) {failed=true;}
                Check(failed && object.ReferenceEquals(state.PeriodGoals[0],original),"Failed delete restores original goal position");
            }
            Check(store.Load().PeriodGoals[0].Name==original.Name,"Failed changes leave disk unchanged");
            long total=state.StudyTicks;engine.DeletePeriodGoal(last.Id,store.Save);
            Check(state.PeriodGoals.Count==2 && state.StudyTicks==total && state.Days.Count==2 && engine.Running,"Delete only removes goal settings");
            Check(!engine.DeletePeriodGoal(Guid.NewGuid().ToString("N"),store.Save),"Delete missing goal is a no-op");
            engine.DeleteDay("2026-12-31",store.Save);
            Check(PeriodProgress.Calculate(state,state.PeriodGoals[0],engine.Today).StudyTicks==90*TimeSpan.TicksPerSecond,"Deleting history reduces included long-term total");
            store.Save(state);store.Save(state);File.WriteAllText(store.FilePath,"broken");
            var recovered=store.Load();Check(recovered.PeriodGoals.Count==2 && recovered.PeriodGoals[0].Id==original.Id && store.RecoveryMessage!=null,"Backup recovery restores long-term goals and stable IDs");
            string legacy=Path.Combine(root,"period-old-data");var legacyStore=new StateStore(legacy);legacyStore.Save(new AppState {StudyTicks=TimeSpan.TicksPerHour,GoalTicks=TimeSpan.TicksPerMinute,Pinned=true});
            string xml=File.ReadAllText(legacyStore.FilePath);xml=xml.Replace("  <PeriodGoals />\r\n","").Replace("  <PeriodGoals />\n","");File.WriteAllText(legacyStore.FilePath,xml);
            var old=legacyStore.Load();Check(old.Version==2 && old.PeriodGoals.Count==0 && old.GoalTicks==TimeSpan.TicksPerMinute && old.Pinned,"Old V2 data retains existing settings without new list");
        }

        private static void PeriodGoalLayoutTests(string root)
        {
            foreach(int dpi in new[] {96,120,144})
            foreach(Size size in new[] {new Size(820,560),new Size(680,460)})
            {
                var clock=new FakeClock {UtcNow=new DateTime(2026,12,14,12,0,0,DateTimeKind.Utc)};
                var state=new AppState();
                state.Days.Add(new DayRecord {Date="2026-12-14",StudyTicks=TimeSpan.FromHours(12).Ticks});
                var one=MakePeriod("2026-12-01","2026-12-31",2400,"本月目标");
                state.PeriodGoals.Add(one);state.PeriodGoals.Add(MakePeriod("2026-12-14","2026-12-20",600,"本周目标"));
                var engine=new ClockEngine(state,clock,TimeZoneInfo.Utc);int saves=0;
                using(var form=new PeriodGoalsForm(engine,dpi,s=>{saves++;}))
                {
                    form.Show();Application.DoEvents();form.Size=new Size(size.Width*dpi/96,size.Height*dpi/96);Application.DoEvents();
                    var grid=(DataGridView)typeof(PeriodGoalsForm).GetField("grid",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
                    Check(grid.Rows.Count==2 && grid.Rows[0].Cells[2].Value.ToString()=="12:00:00","Long-term table shows historical totals " + size + " DPI " + dpi);
                    grid.CurrentCell=grid.Rows[0].Cells[0];grid.Rows[0].Selected=true;
                    typeof(PeriodGoalsForm).GetMethod("RefreshRows",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[] {null});
                    Check((string)grid.SelectedRows[0].Tag==one.Id,"Periodic refresh preserves selection " + size + " DPI " + dpi);
                    var detail=(Label)typeof(PeriodGoalsForm).GetField("detail",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
                    Check(detail.Text.Contains("30.0%") && detail.Text.Contains("28:00:00"),"Selected period shows percent and remaining time " + size + " DPI " + dpi);
                    Check(form.Controls.Cast<Control>().All(c=>form.ClientRectangle.Contains(c.Bounds)) &&
                        form.Controls.OfType<Panel>().All(p=>p.Controls.Cast<Control>().All(c=>p.ClientRectangle.Contains(c.Bounds))),"Long-term panels and buttons fit " + size + " DPI " + dpi);
                    using(var bitmap=new Bitmap(form.Width,form.Height)) {form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"period-"+size.Width+"-"+dpi+".png"));}
                    if(dpi==96 && size.Width==820)
                    {
                        InvokePeriodDelete(form,DialogResult.Cancel);Check(state.PeriodGoals.Count==2 && saves==0,"Cancel deletion preserves long-term settings");
                        InvokePeriodDelete(form,DialogResult.OK);Check(state.PeriodGoals.Count==1 && saves==1,"Confirm deletion removes selected long-term setting only");
                        for(int i=0;i<24;i++) state.PeriodGoals.Add(MakePeriod("2026-12-01","2026-12-31",2400,"目标 "+i));
                        var update=typeof(PeriodGoalsForm).GetMethod("RefreshRows",BindingFlags.Instance|BindingFlags.NonPublic);
                        update.Invoke(form,new object[] {null});
                        grid.CurrentCell=grid.Rows[14].Cells[0];grid.Rows[14].Selected=true;grid.FirstDisplayedScrollingRowIndex=10;
                        string selected=(string)grid.Rows[14].Tag;state.PeriodGoals.Add(MakePeriod("2026-12-01","2026-12-31",60));
                        engine.Switch();clock.Advance(120);update.Invoke(form,new object[] {null});
                        Check((string)grid.SelectedRows[0].Tag==selected && grid.FirstDisplayedScrollingRowIndex==10,"Adding goal and periodic refresh retain selected goal and viewport");
                        Check(grid.Rows[14].Cells[2].Value.ToString()=="12:02:00","Periodic refresh includes active learning without reset");
                    }
                    form.Close();
                }
            }
            foreach(int dpi in new[] {96,120,144})
            using(var dialog=new PeriodGoalEditorForm(PeriodGoal.New(new DateTime(2026,12,14)),dpi))
            {
                dialog.Show();Application.DoEvents();
                Check(dialog.Controls.Cast<Control>().All(c=>dialog.ClientRectangle.Contains(c.Bounds)),"Period editor controls fit DPI "+dpi);
                var hours=dialog.Controls.OfType<NumericUpDown>().Single(c=>c.AccessibleName=="长期目标小时");hours.Value=0;
                dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存").PerformClick();
                Check(dialog.DialogResult!=DialogResult.OK && dialog.Result==null,"Period editor rejects zero target DPI "+dpi);
                hours.Value=99999;dialog.Controls.OfType<NumericUpDown>().Single(c=>c.AccessibleName=="长期目标分钟").Value=59;
                using(var bitmap=new Bitmap(dialog.Width,dialog.Height)) {dialog.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(root,"period-editor-"+dpi+".png"));}
                dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存").PerformClick();
                Check(dialog.Result.TargetTicks==PeriodGoal.MaximumTicks,"Period editor accepts maximum target DPI "+dpi);dialog.Close();
            }
            using(var dialog=new PeriodGoalEditorForm(PeriodGoal.New(new DateTime(2026,12,14)),96))
            {
                dialog.Show();dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="本周").PerformClick();
                var dates=dialog.Controls.OfType<DateTimePicker>().ToArray();
                Check(dates[0].Value.DayOfWeek==DayOfWeek.Monday && (dates[1].Value.Date-dates[0].Value.Date).Days==6,"Week preset uses Monday through Sunday");
                dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="取消").PerformClick();
                Check(dialog.Result==null && dialog.DialogResult==DialogResult.Cancel,"Cancel editor does not produce a goal");dialog.Close();
            }
            using(var form=new ClockForm(new StateStore(Path.Combine(root,"period-entry"))))
            {
                form.Show();Application.DoEvents();
                var entry=form.Controls.OfType<SoftButton>().Single(b=>b.Text=="长期");entry.PerformClick();entry.PerformClick();
                Check(Application.OpenForms.Cast<Form>().OfType<PeriodGoalsForm>().Count()==1,"Repeated long-term entry activates single existing window");
                form.Close();Application.DoEvents();
                Check(!Application.OpenForms.Cast<Form>().OfType<PeriodGoalsForm>().Any(),"Main window closure disposes long-term child window");
            }
        }
        private static void InvokePeriodDelete(PeriodGoalsForm form,DialogResult choice)
        {
            bool confirmed=false;
            using(var timer=new System.Windows.Forms.Timer {Interval=50})
            {
                timer.Tick+=delegate
                {
                    var confirm=Application.OpenForms.Cast<Form>().OfType<ConfirmForm>().FirstOrDefault();
                    if(confirm==null) return;confirmed=true;timer.Stop();confirm.DialogResult=choice;confirm.Close();
                };
                timer.Start();typeof(PeriodGoalsForm).GetMethod("DeleteSelected",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);
            }
            Check(confirmed,"Long-term deletion displays confirmation before "+choice);
        }
    }
}
