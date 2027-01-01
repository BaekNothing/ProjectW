using System;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class MilestoneSimulation
    {
        public int RepresentativeIndex
        {
            get
            {
                for (int i = 0; i < Crew.Count; i++)
                    if (Crew[i].Representative && !Crew[i].Departed) return i;
                return -1;
            }
        }

        public int EmployeeAge(CrewMember member) => member.EntryAge + GameCalendar.YearsBetween(
            Math.Max(1, member.EmploymentStartDay), member.Departed ? member.EmploymentEndDay : Day, CalendarOffset);

        private void InitializeCareers()
        {
            if (!IsCompany) return;
            bool needRepresentative = RepresentativeIndex < 0;
            for (int i = 0; i < Crew.Count; i++)
            {
                CrewMember member = Crew[i];
                if (needRepresentative && !member.Departed)
                {
                    member.Representative = true;
                    needRepresentative = false;
                }
                if (member.Representative && !member.Departed) InitializeRepresentative(member);
                if (member.EntryAge <= 0) member.EntryAge = member.Representative ? 30 : 25 + new CompanyRandom(Company.Seed + i * 137).Next(16);
            }
        }

        private void InitializeRepresentative(CrewMember member)
        {
            if (!Company.AllowanceSet)
            {
                Company.RepresentativeAllowance = CurrentBaseSalary(member);
                Company.AllowanceSet = true;
            }
            if (member.PlannedLeaveStartDay > 0 && !string.IsNullOrEmpty(Company.LeaveWarning) &&
                Company.LeaveWarning.StartsWith(member.Name + " · 연차 ", StringComparison.Ordinal))
            {
                Company.LeaveWarning = Company.LeaveTaskId = null;
                Company.LeaveHardRisk = false;
            }
            member.PlannedLeaveStartDay = member.PlannedLeaveDays = member.PersonalLeaveDays = 0;
            member.ActiveAbsenceKind = PersonnelRequestKind.None;
            member.AnnualLeaveUsed = 0;
        }

        public const int MaxRepresentativeAllowance = 10000;

        public bool SetRepresentativeAllowance(int amount)
        {
            int index = RepresentativeIndex;
            if (!IsCompany || IsLost || index < 0 || amount < 0 || amount > MaxRepresentativeAllowance) return false;
            Company.RepresentativeAllowance = amount;
            return true;
        }

        public bool ChooseRepresentative(int index)
        {
            if (!IsCompany || !Company.ChoosingPolicy || index < 0 || index >= Crew.Count ||
                !Crew[index].FoundingMember || Crew[index].Departed) return false;
            for (int i = 0; i < Crew.Count; i++)
            {
                CrewMember member = Crew[i];
                member.Representative = index == i;
                if (member.FoundingMember && !string.IsNullOrEmpty(member.Memo))
                    member.Memo = member.Representative ? member.Memo.Replace("공동창업자 · ", "대표 · ")
                        : member.Memo.Replace("대표 · ", "공동창업자 · ");
            }
            RecordCompanyEvent("대표 취임 · " + Crew[index].Name);
            return true;
        }

        public bool SetExecutiveMode(int mode)
        {
            int index = RepresentativeIndex;
            if (!IsCompany || IsLost || index < 0 || mode < 0 || mode > 2) return false;
            Crew[index].ExecutiveMode = mode;
            if (mode == 2)
            {
                foreach (WorkTask task in Tasks)
                {
                    if (task.State == TaskState.Complete || task.State == TaskState.Failed) continue;
                    if (task.AssignedCharacter == index) Detach(task, true);
                    if (task.ScheduledWorker == index) { task.ScheduledDay = 0; task.ScheduledWorker = -1; }
                    if (task.ForecastEmployeeId == Crew[index].Id) task.ForecastEmployeeId = null;
                }
                RefreshStates();
            }
            BuildPrioritySchedule();
            return true;
        }

        private bool ExecutiveWeekend(CrewMember member, int day) =>
            member.Representative && member.ExecutiveMode == 1 && WeekdayOn(day) >= Weekday.Saturday &&
            !GameCalendar.IsHoliday(day, CalendarOffset);

        private int CofounderIndex
        {
            get
            {
                for (int i = 0; i < Crew.Count; i++)
                    if (!Crew[i].Departed && Crew[i].FoundingMember && !Crew[i].Representative) return i;
                return -1;
            }
        }

        private int KeyEmployee(int partner)
        {
            int best = -1;
            for (int i = 0; i < Crew.Count; i++)
            {
                if (i == partner || Crew[i].Departed || Crew[i].Representative) continue;
                if (best < 0 || Crew[i].Experience > Crew[best].Experience) best = i;
            }
            return best;
        }

        private bool MayFollowPartner(int index, int partner, int key)
        {
            CrewMember member = Crew[index];
            if (index == partner || member.Departed || member.Representative || key < 0) return false;
            return index == key || (member.Experience >= 30 && member.Experience * 5 >= Crew[key].Experience * 4);
        }

        public string DepartureDescription
        {
            get
            {
                int partner = CofounderIndex;
                if (partner < 0) return "공동창업자가 이미 퇴사했습니다.";
                int key = KeyEmployee(partner);
                string names = "";
                for (int i = 0; i < Crew.Count; i++)
                    if (MayFollowPartner(i, partner, key))
                        names += (names == "" ? "" : ", ") + Crew[i].Name;
                return Crew[partner].Name + " 독립 · " + (key < 0 ? "동반 이탈 대상 없음" :
                    "독립 허용 시 50% 확률로 함께 퇴사할 직원 · " + names);
            }
        }

        private void DepartEmployee(int index, string reason)
        {
            CrewMember member = Crew[index];
            if (member.Departed || member.Representative) return;
            member.Departed = true;
            member.EmploymentEndDay = Day;
            foreach (MailEvent mail in Mail)
                if (mail.IsPersonnelRequest && !mail.Resolved && mail.PersonnelCrewIndex == index)
                { mail.Resolved = true; mail.Read = true; mail.Instruction = reason; }
            ApplyDepartureHandover(index);
            string detail = member.Name + " · " + reason;
            member.History.Add(Date(Day) + " " + reason);
            Log("퇴사: " + detail);
            PublishNews("인력 변동", detail, true);
        }

        private void ReviewCareers()
        {
            for (int i = 0; i < Crew.Count; i++)
            {
                CrewMember member = Crew[i];
                if (member.Departed) continue;
                if (EmployeeAge(member) >= 65)
                {
                    if (member.Representative) { EndCompany("대표 정년퇴임"); return; }
                    DepartEmployee(i, "만 65세 정년퇴임");
                }
                else if (member.Representative)
                {
                    if (member.Health <= 0) { EndCompany("대표 건강 악화로 은퇴"); return; }
                    if (member.Health <= 20 && !Company.HealthWarning)
                        PublishNews("대표 건강 위기", "인사에서 경영 전담으로 전환하세요. 건강을 모두 잃으면 강제 은퇴합니다.", true);
                    Company.HealthWarning = member.Health <= 20;
                }
            }
        }

        public bool HasAccountant
        {
            get
            {
                foreach (CrewMember member in Crew)
                    if (member.Accountant && !member.Departed) return true;
                return false;
            }
        }

        public bool AccountantPending
        {
            get
            {
                foreach (RecruitmentRequest request in Recruitments)
                    if (request.Accountant && !request.Completed) return true;
                return false;
            }
        }

        public bool CanHireAccountant => IsCompany && !IsLost && HasPortfolio && ActiveEmployees >= 5 &&
            CompanyValue >= 5000 && !HasAccountant && !AccountantPending && ActiveEmployees < CompanyCapacity;

        public bool RecruitAccountant()
        {
            if (!CanHireAccountant || !StartRecruitment()) return false;
            RecruitmentRequest request = Recruitments[Recruitments.Length - 1];
            request.Accountant = true;
            request.TargetSpecialty = WorkRole.Management;
            request.BaselineCrewIndex = SelectCompanyTemplate(WorkRole.Management);
            RecordCompanyEvent("전문 회계인 채용 시작 · " + request.CandidateName);
            return true;
        }

        public bool CanSellCompany => IsCompany && !IsLost && BusinessPhase == 4 && Company.Payable == 0 && CompanyValue >= 5000;
        public bool CanListCompany => CanSellCompany && CompanyValue >= 10000 && ActiveEmployees >= 6 && HasAccountant;

        public const string TeamEnding = "대기업 팀 입사";
        private bool TeamEligible => CompanyYears == 5 && ActiveEmployees >= 1 && ActiveEmployees <= 5;
        public bool CanJoinTeam => IsCompany && !IsLost && Company.TeamOfferPending && TeamEligible;

        public bool DeclineTeamOffer()
        {
            if (!CanJoinTeam) return false;
            Company.TeamOfferPending = false;
            RecordCompanyEvent("팀 입사 제안 거절 · 독립 경영 유지");
            return true;
        }

        private void ReviewMilestones()
        {
            if (Company.TeamOfferPending && !TeamEligible)
            {
                Company.TeamOfferPending = false;
                RecordCompanyEvent("대기업 팀 입사 제안 만료");
            }
            if (!Company.TeamOfferSeen && TeamEligible)
            {
                Company.TeamOfferSeen = Company.TeamOfferPending = true;
                PublishNews("대기업의 팀 입사 제안", "신사업본부에서 대표와 팀원 전원을 한 팀으로 영입하고 싶다고 합니다. " +
                    "만 6년이 되거나 재직자가 6명으로 늘기 전에 회사의 연대기 · 종료에서 결정하세요.");
            }
            if (CompanyYears < 10) return;
            if (!Company.DecadeAnnounced)
            {
                Company.DecadeAnnounced = true;
                PublishNews("창업 10주년", "계속 경영하거나 연대기 · 종료에서 기업 매각과 상장 요건을 확인하세요.");
            }
            if (!Company.SaleAnnounced && CanSellCompany)
            {
                Company.SaleAnnounced = true;
                PublishNews("인수 제안 도착", "기업 매각 시 대표 귀속액 " + Woon(CompanyValue * Company.FounderShare / 100) +
                    " · 연대기에서 결정합니다. 매각 시점의 가치와 지분으로 정산합니다.");
            }
            if (!Company.ListingAnnounced && CanListCompany)
            {
                Company.ListingAnnounced = true;
                PublishNews("상장 요건 충족", "연대기에서 상장 엔딩을 선택하거나 계속 운영할 수 있습니다.");
            }
        }
    }
}
