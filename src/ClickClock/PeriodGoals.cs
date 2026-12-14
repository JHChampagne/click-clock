using System;
using System.Globalization;
using System.Linq;

namespace DualClock
{
    public sealed class PeriodGoal
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string StartDate { get; set; }
        public string EndDate { get; set; }
        public long TargetTicks { get; set; }
        public const long MaximumTicks = 5999999L * TimeSpan.TicksPerMinute;

        public static string DateKey(DateTime date) { return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        public static PeriodGoal New(DateTime today)
        {
            var first = new DateTime(today.Year, today.Month, 1);
            return new PeriodGoal { Id=Guid.NewGuid().ToString("N"), Name="本月目标",
                StartDate=DateKey(first), EndDate=DateKey(first.AddDays(DateTime.DaysInMonth(first.Year,first.Month)-1)),
                TargetTicks=40*TimeSpan.TicksPerHour };
        }
        public static bool Valid(PeriodGoal goal)
        {
            DateTime start,end; Guid id;
            return goal!=null && Guid.TryParse(goal.Id,out id) && id!=Guid.Empty &&
                !string.IsNullOrWhiteSpace(goal.Name) && goal.Name.Trim().Length<=40 &&
                DateTime.TryParseExact(goal.StartDate,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out start) &&
                DateTime.TryParseExact(goal.EndDate,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out end) &&
                start.Year>=1753 && end.Year<=9998 && start<=end && goal.TargetTicks>=TimeSpan.TicksPerMinute && goal.TargetTicks<=MaximumTicks &&
                goal.TargetTicks%TimeSpan.TicksPerMinute==0;
        }
        public PeriodGoal Copy()
        { return new PeriodGoal { Id=Id,Name=Name,StartDate=StartDate,EndDate=EndDate,TargetTicks=TargetTicks }; }
    }

    public sealed class PeriodProgress
    {
        public long StudyTicks { get; private set; }
        public double Percent { get; private set; }
        public string Status { get; private set; }
        public long Difference { get; private set; }
        public bool Reached { get; private set; }
        public static PeriodProgress Calculate(AppState state,PeriodGoal goal,string today)
        {
            if(!PeriodGoal.Valid(goal)) throw new ArgumentException("Invalid period goal");
            long total=state.Days.Where(d=>string.CompareOrdinal(d.Date,goal.StartDate)>=0 &&
                string.CompareOrdinal(d.Date,goal.EndDate)<=0).Sum(d=>d.StudyTicks);
            bool reached=total>=goal.TargetTicks;
            return new PeriodProgress { StudyTicks=total,Percent=(double)total/goal.TargetTicks*100,
                Reached=reached,Difference=reached ? total-goal.TargetTicks : goal.TargetTicks-total,
                Status=reached ? "已达成" : string.CompareOrdinal(today,goal.StartDate)<0 ? "未开始" :
                    string.CompareOrdinal(today,goal.EndDate)>0 ? "已结束未达成" : "进行中" };
        }
    }
}
