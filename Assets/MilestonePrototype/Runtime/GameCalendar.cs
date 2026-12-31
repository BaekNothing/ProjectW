namespace ProjectW.MilestonePrototype
{
    public static class GameCalendar
    {
        public const int DaysPerYear = 365;
        public const int StartMonth = 10;
        public const int StartDayOfMonth = 1;

        private static readonly int[] DaysInMonth =
        {
            31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31
        };

        // Korean public and substitute holidays, python-holidays 0.111 (KR), 2026–2050.
        private static readonly int[] Holidays =
        {
            20260101, 20260216, 20260217, 20260218, 20260301, 20260302, 20260501, 20260505, 20260524, 20260525, 20260603, 20260606, 20260717, 20260815, 20260817, 20260924, 20260925, 20260926, 20261003, 20261005, 20261009, 20261225,
            20270101, 20270206, 20270207, 20270208, 20270209, 20270301, 20270501, 20270503, 20270505, 20270513, 20270606, 20270717, 20270719, 20270815, 20270816, 20270914, 20270915, 20270916, 20271003, 20271004, 20271009, 20271011, 20271225, 20271227,
            20280101, 20280126, 20280127, 20280128, 20280301, 20280412, 20280501, 20280502, 20280505, 20280606, 20280717, 20280815, 20281002, 20281003, 20281004, 20281005, 20281009, 20281225,
            20290101, 20290212, 20290213, 20290214, 20290301, 20290501, 20290505, 20290507, 20290520, 20290521, 20290606, 20290717, 20290815, 20290921, 20290922, 20290923, 20290924, 20291003, 20291009, 20291225,
            20300101, 20300202, 20300203, 20300204, 20300205, 20300301, 20300327, 20300501, 20300505, 20300506, 20300509, 20300606, 20300612, 20300717, 20300815, 20300911, 20300912, 20300913, 20301003, 20301009, 20301225,
            20310101, 20310122, 20310123, 20310124, 20310301, 20310303, 20310501, 20310505, 20310528, 20310606, 20310717, 20310815, 20310930, 20311001, 20311002, 20311003, 20311009, 20311225,
            20320101, 20320210, 20320211, 20320212, 20320301, 20320414, 20320501, 20320503, 20320505, 20320516, 20320517, 20320606, 20320717, 20320719, 20320815, 20320816, 20320918, 20320919, 20320920, 20320921, 20321003, 20321004, 20321009, 20321011, 20321225, 20321227,
            20330101, 20330130, 20330131, 20330201, 20330202, 20330301, 20330501, 20330502, 20330505, 20330506, 20330606, 20330717, 20330718, 20330815, 20330907, 20330908, 20330909, 20331003, 20331009, 20331010, 20331225, 20331226,
            20340101, 20340218, 20340219, 20340220, 20340221, 20340301, 20340501, 20340505, 20340525, 20340531, 20340606, 20340717, 20340815, 20340926, 20340927, 20340928, 20341003, 20341009, 20341225,
            20350101, 20350207, 20350208, 20350209, 20350301, 20350328, 20350501, 20350505, 20350507, 20350515, 20350606, 20350717, 20350815, 20350915, 20350916, 20350917, 20350918, 20351003, 20351009, 20351225,
            20360101, 20360127, 20360128, 20360129, 20360130, 20360301, 20360303, 20360409, 20360501, 20360503, 20360505, 20360506, 20360606, 20360717, 20360815, 20361003, 20361004, 20361005, 20361006, 20361007, 20361009, 20361225,
            20370101, 20370214, 20370215, 20370216, 20370217, 20370301, 20370302, 20370501, 20370505, 20370522, 20370606, 20370717, 20370815, 20370817, 20370923, 20370924, 20370925, 20371003, 20371005, 20371009, 20371225,
            20380101, 20380203, 20380204, 20380205, 20380301, 20380501, 20380503, 20380505, 20380511, 20380602, 20380606, 20380717, 20380719, 20380815, 20380816, 20380912, 20380913, 20380914, 20380915, 20381003, 20381004, 20381009, 20381011, 20381225, 20381227,
            20390101, 20390123, 20390124, 20390125, 20390126, 20390301, 20390430, 20390501, 20390502, 20390503, 20390505, 20390606, 20390717, 20390718, 20390815, 20391001, 20391002, 20391003, 20391004, 20391005, 20391009, 20391010, 20391225, 20391226,
            20400101, 20400211, 20400212, 20400213, 20400214, 20400301, 20400328, 20400411, 20400501, 20400505, 20400507, 20400518, 20400606, 20400717, 20400815, 20400920, 20400921, 20400922, 20401003, 20401009, 20401225,
            20410101, 20410131, 20410201, 20410202, 20410301, 20410501, 20410505, 20410506, 20410507, 20410606, 20410717, 20410815, 20410909, 20410910, 20410911, 20411003, 20411009, 20411225,
            20420101, 20420121, 20420122, 20420123, 20420301, 20420303, 20420501, 20420505, 20420526, 20420604, 20420606, 20420717, 20420815, 20420927, 20420928, 20420929, 20420930, 20421003, 20421009, 20421225,
            20430101, 20430209, 20430210, 20430211, 20430301, 20430302, 20430501, 20430505, 20430516, 20430518, 20430606, 20430717, 20430815, 20430817, 20430916, 20430917, 20430918, 20431003, 20431005, 20431009, 20431225,
            20440101, 20440129, 20440130, 20440131, 20440201, 20440301, 20440413, 20440501, 20440502, 20440505, 20440506, 20440606, 20440717, 20440718, 20440815, 20441003, 20441004, 20441005, 20441006, 20441009, 20441010, 20441225, 20441226,
            20450101, 20450216, 20450217, 20450218, 20450301, 20450329, 20450501, 20450505, 20450524, 20450606, 20450717, 20450815, 20450924, 20450925, 20450926, 20450927, 20451003, 20451009, 20451225,
            20460101, 20460205, 20460206, 20460207, 20460301, 20460501, 20460505, 20460507, 20460513, 20460514, 20460606, 20460613, 20460717, 20460815, 20460914, 20460915, 20460916, 20460917, 20461003, 20461009, 20461225,
            20470101, 20470125, 20470126, 20470127, 20470128, 20470301, 20470501, 20470502, 20470505, 20470506, 20470606, 20470717, 20470815, 20471003, 20471004, 20471005, 20471007, 20471009, 20471225,
            20480101, 20480213, 20480214, 20480215, 20480301, 20480302, 20480415, 20480501, 20480505, 20480520, 20480606, 20480717, 20480815, 20480817, 20480921, 20480922, 20480923, 20481003, 20481005, 20481009, 20481225,
            20490101, 20490201, 20490202, 20490203, 20490301, 20490501, 20490503, 20490505, 20490509, 20490510, 20490606, 20490717, 20490719, 20490815, 20490816, 20490910, 20490911, 20490912, 20490913, 20491003, 20491004, 20491009, 20491011, 20491225, 20491227,
            20500101, 20500122, 20500123, 20500124, 20500125, 20500301, 20500330, 20500501, 20500502, 20500505, 20500528, 20500530, 20500601, 20500606, 20500717, 20500718, 20500815, 20500929, 20500930, 20501001, 20501003, 20501009, 20501010, 20501225, 20501226,
        };

        // Offset zero preserves Monday as the first day of older campaigns (2026-01-05).
        public static int StartOffset(int seed) => new CompanyRandom(seed).Next(365) - 4;

        public static Weekday WeekdayAt(int day, int offset) =>
            (Weekday)((day + offset + 6) % 7);

        private static int DateKey(int day, int offset)
        {
            int elapsed = day + offset + 3;
            int year = 2026;
            while (true)
            {
                bool leap = year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
                int length = leap ? 366 : 365;
                if (elapsed < length)
                {
                    for (int month = 1; month <= 12; month++)
                    {
                        int days = DaysInMonth[month - 1] + (month == 2 && leap ? 1 : 0);
                        if (elapsed < days) return year * 10000 + month * 100 + elapsed + 1;
                        elapsed -= days;
                    }
                }
                elapsed -= length;
                year++;
            }
        }

        public static int MonthIndex(int day, int offset)
        {
            int date = DateKey(day, offset);
            return (date / 10000 - 2026) * 12 + date / 100 % 100 - 1;
        }

        public static int YearsBetween(int start, int end, int offset)
        {
            int a = DateKey(start, offset), b = DateKey(end, offset);
            return b / 10000 - a / 10000 - (b % 10000 < a % 10000 ? 1 : 0);
        }

        public static int CalendarDay(int day, int offset) => DateKey(day, offset) % 100;

        public static int FoundingPeriod(int day, int offset)
        {
            int months = MonthIndex(day, offset) - MonthIndex(1, offset);
            // Clamp a 29th–31st founding date to the last day of shorter months.
            if (CalendarDay(day, offset) < CalendarDay(1, offset) && CalendarDay(day + 1, offset) != 1)
                months--;
            return months / 4;
        }

        public static bool IsAnniversary(int day, int offset) =>
            day > 1 && DateKey(day, offset) % 10000 == DateKey(1, offset) % 10000;

        public static int SettlementDay(int day, int offset)
        {
            int current = CalendarDay(day, offset);
            if (current <= 24) return day + 24 - current;
            // Advance to the next month, including leap February.
            while (CalendarDay(day, offset) != 1) day++;
            return day + 23;
        }

        public static string Date(int day, int offset)
        {
            if (day <= 0) return "미정";
            if (day == int.MaxValue) return "상시";
            int key = DateKey(day, offset);
            return $"{key / 100 % 100:00}/{key % 100:00}";
        }

        public static bool IsDayOff(int day, int offset)
        {
            return WeekdayAt(day, offset) >= Weekday.Saturday || IsHoliday(day, offset);
        }

        public static bool IsHoliday(int day, int offset)
        {
            int date = DateKey(day, offset);
            if (date > 20501231)
            {
                int md = date % 10000;
                return md == 101 || md == 301 || md == 501 || md == 505 || md == 606 ||
                    md == 717 || md == 815 || md == 1003 || md == 1009 || md == 1225;
            }
            int low = 0, high = Holidays.Length - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (Holidays[mid] == date) return true;
                if (Holidays[mid] < date) low = mid + 1;
                else high = mid - 1;
            }
            return false;
        }

        public static string FormatDay(int gameDay)
        {
            if (gameDay <= 0) return "날짜 없음";

            GetDate(gameDay, out int year, out int month, out int dayOfMonth);
            string yearText = year > 1 ? $"{year}년차 " : string.Empty;
            return $"DAY {gameDay:00} · {yearText}{month}월 {dayOfMonth}일 · {Quarter(month)}분기";
        }

        public static void GetDate(int gameDay, out int year, out int month, out int dayOfMonth)
        {
            int elapsedDays = gameDay > 0 ? gameDay - 1 : 0;
            int startOffset = DaysBeforeMonth(StartMonth) + StartDayOfMonth - 1;
            year = elapsedDays / DaysPerYear + 1;
            int dayOfYear = (startOffset + elapsedDays % DaysPerYear) % DaysPerYear;

            month = 1;
            while (dayOfYear >= DaysInMonth[month - 1])
            {
                dayOfYear -= DaysInMonth[month - 1];
                month++;
            }

            dayOfMonth = dayOfYear + 1;
        }

        public static int Quarter(int month)
        {
            if (month < 1) month = 1;
            if (month > 12) month = 12;
            return (month - 1) / 3 + 1;
        }

        private static int DaysBeforeMonth(int month)
        {
            int total = 0;
            for (int index = 0; index < month - 1; index++) total += DaysInMonth[index];
            return total;
        }
    }
}
