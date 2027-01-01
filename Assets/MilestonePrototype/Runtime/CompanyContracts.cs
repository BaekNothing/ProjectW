using System;

namespace ProjectW.MilestonePrototype
{
    // CompanyManagement §35. Charges accrue on entry to a calendar day, before production.
    public sealed partial class MilestoneSimulation
    {
        public static int DailyDamages(int value, int day)
        {
            if (day <= 0 || value <= 0) return 0;
            int rate = day <= 3 ? 5 : day <= 7 ? 10 : day <= 14 ? 20 : 30;
            return Math.Max(1, (value * rate + 500) / 1000);
        }

        public static int TotalDamages(int value, int days) =>
            Math.Min(3, Math.Max(0, days)) * DailyDamages(value, 1) +
            Math.Min(4, Math.Max(0, days - 3)) * DailyDamages(value, 4) +
            Math.Min(7, Math.Max(0, days - 7)) * DailyDamages(value, 8) +
            Math.Max(0, days - 14) * DailyDamages(value, 15);

        public string CrisisSummary()
        {
            int count = 0, total = 0;
            foreach (WorkGroup work in Groups)
                if (work.InBreach) { count++; total += DailyDamages(work.RewardCredits, work.LateDays); }
            return count == 0 ? "" : "불이행 " + count + "건 · -" + Woon(total) + "/일";
        }

        private static int OvertimePay(int salary) => Math.Max(1, (salary + 30) / 60);

        private void CheckContractDay(WorkGroup work, DayReport report)
        {
            if (!work.SoftDeadlineMissed && Day > work.SoftDeadline)
            {
                work.SoftDeadlineMissed = work.SoftPenaltyApplied = true;
                report.Lines.Add("고객 독촉 · " + work.Name + " · 최종 납기 " + Date(work.HardDeadline));
                if (Day <= work.HardDeadline)
                    Mail.Add(new MailEvent { Id = "remind-" + work.Id, From = Client(work.ClientId)?.Name ?? "발주처",
                        ClientId = work.ClientId, Subject = "진행 상황 요청 · " + work.Name, ArrivalDay = Day,
                        Body = Date(work.HardDeadline) + "까지 납품해 주세요. 이후 매일 지체상금이 발생합니다.", Resolved = true });
            }
            int late = Day - work.HardDeadline;
            if (late <= work.LateDays) return;
            if (work.LateDays == 0)
            {
                work.Priority = -1;
                work.Urgent = work.AllOut = true;
                ChangeDeliveryTrust(work, 10);
                foreach (WorkTask task in Tasks)
                    if (task.GroupId == work.Id && task.State != TaskState.Complete)
                    {
                        task.ScheduledWorker = -1;
                        task.ScheduledDay = task.ForecastStart = task.ForecastEnd = task.ReservedThrough = 0;
                        task.ForecastOutput = 0;
                    }
                PublishNews("계약 불이행 · " + work.Name, "최우선 배정 및 강제 야근 · 신뢰 -10%p\n오늘 지체상금 " +
                    Woon(DailyDamages(work.RewardCredits, late)) + " · 휴일에도 부과됩니다. 경영 대시보드에서 대응하세요.", true);
            }
            if (late >= 15 && work.LateDays < 15)
            {
                SeverClient(work);
                PublishNews("장기 불이행 · " + work.Name, "거래 중단 · 신뢰 추가 -15%p · 매일 계약액 3% 배상", true);
            }
            work.LateDays = late;
            int amount = DailyDamages(work.RewardCredits, late);
            work.Damages += amount;
            ChangeFunds(-amount, "지체상금 · " + work.Name);
            report.Lines.Add(work.Name + " · 지연 " + late + "일 · 누적 -" + Woon(work.Damages));
        }

        private void SeverClient(WorkGroup work)
        {
            ChangeDeliveryTrust(work, 15);
            if (Client(work.ClientId)?.Active == true)
                LoseClients(work.CompanyIndustry, null, 1, work.Name, new[] { work.ClientId });
        }

        private bool OwnsContract(WorkGroup work)
        {
            foreach (WorkGroup contract in Groups) if (contract == work) return true;
            return false;
        }

        public bool TerminateContract(WorkGroup work)
        {
            if (!IsCompany || IsLost || work?.InBreach != true || !OwnsContract(work) || PendingDelivery != null) return false;
            ChangeFunds(-TerminationFee(work), "계약 해지 배상 · " + work.Name);
            if (work.LateDays < 15) SeverClient(work);
            work.State = WorkState.Failed;
            work.Urgent = work.AllOut = false;
            foreach (WorkTask task in Tasks)
                if (task.GroupId == work.Id && task.State != TaskState.Complete)
                {
                    Detach(task, false);
                    task.State = TaskState.Failed;
                    task.ScheduledWorker = task.PlannedCharacter = -1;
                    task.ScheduledDay = task.SupportDay = 0;
                }
            RecordCompanyEvent("배상 해지 · " + work.Name);
            RefreshStates();
            MobilizeContracts();
            return true;
        }

        public static int TerminationFee(WorkGroup work) => (work.RewardCredits + 1) / 2;

        private bool OnEmergencyDuty(int worker)
        {
            if (!IsCompany || worker < 0) return false;
            foreach (WorkTask task in Tasks)
                if (task.AssignedCharacter == worker && IsOngoingAssignment(task) && ParentWork(task)?.InBreach == true)
                    return true;
            return false;
        }

        // Keep active emergency assignments stable. Only take a worker for a ready branch.
        private void MobilizeContracts()
        {
            if (IsCompanyHoliday(Day)) return;
            foreach (WorkGroup work in Groups)
            {
                if (!work.InBreach) continue;
                foreach (WorkTask task in Tasks)
                {
                    if (task.GroupId != work.Id || (task.State != TaskState.Available && task.State != TaskState.Active)
                        || !AutomaticDependenciesComplete(task)) continue;
                    int current = task.AssignedCharacter;
                    if (current >= 0 && (!Crew[current].Available || Crew[current].MedicalLeaveDay == Day || task.IsParallelAssignment))
                        Detach(task, true);
                    if (task.AssignedCharacter < 0)
                    {
                        int best = -1;
                        float highest = float.MinValue;
                        for (int i = 0; i < Crew.Count; i++)
                        {
                            if (!Crew[i].Available || Crew[i].MedicalLeaveDay == Day || OnEmergencyDuty(i)) continue;
                            float score = ExpectedDailyOutput(task, i) + (WorkerCanTakePrimary(i) ? .15f : 0f);
                            if (score <= highest) continue;
                            highest = score;
                            best = i;
                        }
                        if (best < 0 || !AssignPrimary(task, best)) continue;
                    }
                    foreach (WorkTask other in Tasks)
                        if (other != task && other.AssignedCharacter == task.AssignedCharacter && IsOngoingAssignment(other))
                            Detach(other, true);
                }
            }
        }

        public int UrgentHiringCost => balance.BaseSalary;
        public int SupportCost => Math.Max(1, (balance.BaseSalary + 6) / 12);
        public bool CrisisActionAvailable(WorkTask task) => IsCompany && !IsLost && PendingDelivery == null &&
            task != null && (task.State == TaskState.Active || task.State == TaskState.Available) &&
            ParentWork(task)?.InBreach == true && AutomaticDependenciesComplete(task);

        public bool CanHireImmediately(WorkTask task)
        {
            if (!CrisisActionAvailable(task) || Resources < UrgentHiringCost) return false;
            int reserved = ActiveEmployees;
            foreach (RecruitmentRequest request in Recruitments) if (!request.Completed) reserved++;
            return reserved < CompanyCapacity && (Company.MovingTo < 0 ||
                reserved < CompanyRules.Offices[Company.MovingTo].Capacity);
        }

        public bool HireImmediately(WorkTask task)
        {
            if (!CanHireImmediately(task) ||
                !RecruitForRole(null, (int)task.RequiredRole)) return false;
            ChangeFunds(-UrgentHiringCost, "긴급 채용");
            CompleteRecruitments(new DayReport());
            int hire = Recruitments[Recruitments.Length - 1].HiredCrewIndex;
            int previous = task.AssignedCharacter;
            if (previous >= 0 && ExpectedDailyOutput(task, hire) > ExpectedDailyOutput(task, previous))
                Detach(task, true);
            if (task.AssignedCharacter < 0) AssignPrimary(task, hire);
            MobilizeContracts();
            return true;
        }

        public bool OrderSupport(WorkTask task)
        {
            if (!CrisisActionAvailable(task) || IsCompanyHoliday(Day) || Resources < SupportCost || task.SupportDay == Day) return false;
            task.SupportDay = Day;
            ChangeFunds(-SupportCost, "외부 지원 · " + task.Name);
            return true;
        }

        private void ApplyExternalSupport(DayReport report)
        {
            foreach (WorkTask task in Tasks)
            {
                if (task.SupportDay != Day || task.State == TaskState.Complete || task.State == TaskState.Failed) continue;
                if (task.StartedDay == 0) task.StartedDay = Day;
                float output = Math.Min(1f, task.RemainingWork);
                task.Progress += output;
                AddRecord(task, "프리랜서", RecordKind.Output, "외부 지원", -1, output, TaskOutcome.Success);
                if (task.RemainingWork <= .001f) CompleteTask(task, null, report);
            }
        }

        public bool Delegated(WorkRole role)
        {
            if (IsCompany)
                foreach (CrewMember member in Crew)
                    if (member.TeamLead && member.Specialty == role && !member.Departed) return true;
            return false;
        }

        public bool ToggleLead(CrewMember leader)
        {
            if (!IsCompany || IsLost || leader == null || leader.Departed || leader.Representative || EmployeeIndex(leader.Id) < 0 || Crew[EmployeeIndex(leader.Id)] != leader) return false;
            bool enable = !leader.TeamLead;
            foreach (CrewMember member in Crew)
                if (member.Specialty == leader.Specialty) member.TeamLead = member == leader && enable;
            RecordCompanyEvent(leader.Name + (enable ? " · 직무 팀장 임명" : " · 위임 해제"));
            return true;
        }

        public string Workload()
        {
            int capacity = 0, demand = 0;
            foreach (CrewMember member in Crew) if (member.Available) capacity++;
            foreach (WorkTask task in Tasks)
                if (task.State == TaskState.Active || task.State == TaskState.Available) demand++;
            int load = demand * 100 / Math.Max(1, capacity);
            string status = load > 100 ? "인력 부족" : load > 95 ? "대응 곤란" : load > 85 ? "수주 주의" :
                load >= 70 ? "안정" : load >= 50 ? "여유" : "여유 인력 많음";
            return "실무 부하 " + (capacity == 0 ? "가용 인력 없음" : load + "% · " + status) +
                " · 착수 가능 업무 " + demand + "건 / 가용 " + capacity + "명";
        }

        private int ContractFinish(WorkGroup work, TaskScheduleEstimate[] plan)
        {
            int finish = Day;
            foreach (WorkTask task in Tasks)
            {
                if (task.GroupId != work.Id || task.State == TaskState.Complete) continue;
                var estimate = FindPriorityEstimate(plan, plan.Length, task.Id);
                if (estimate == null || estimate.WorkerIndex < 0) return -1;
                finish = Math.Max(finish, estimate.CompletionDay);
            }
            return finish;
        }

        private void CheckContractRisk(TaskScheduleEstimate[] plan)
        {
            foreach (WorkGroup work in Groups)
            {
                if (work.CompanyKind != CompanyOpportunityKind.Contract || !work.HasDeliverable || work.InBreach ||
                    work.State == WorkState.Failed || work.State == WorkState.Complete || work.State == WorkState.Locked) continue;
                int finish = ContractFinish(work, plan);
                bool danger = finish < 0 || finish > work.HardDeadline;
                if (danger && !work.RiskReported)
                    Log("납기 위험 · " + work.Name + " · " + ContractForecast(work, plan));
                work.RiskReported = danger;
            }
        }

        public string ContractForecast(WorkGroup work, TaskScheduleEstimate[] plan)
        {
            int finish = ContractFinish(work, plan);
            string info = "최종 납기 " + Date(work.HardDeadline);
            if (finish < 0) return info + " · 배치 불가 · 인력 또는 자동 배정을 확인하세요.";
            int days = Math.Max(0, finish - work.HardDeadline);
            info += " · 예상 완료 " + Date(finish);
            if (days > 0)
            {
                int pay = work.NightPay;
                foreach (WorkTask task in Tasks)
                {
                    if (task.GroupId != work.Id || task.State == TaskState.Complete) continue;
                    var stage = FindPriorityEstimate(plan, plan.Length, task.Id);
                    int nights = Math.Min(stage.DurationDays, Math.Max(0, stage.CompletionDay - work.HardDeadline));
                    pay += nights * OvertimePay(CurrentBaseSalary(Crew[stage.WorkerIndex]));
                }
                info += " · " + days + "일 지연\n예상 누적 지체상금 " + Woon(TotalDamages(work.RewardCredits, days)) +
                    " · 야근 수당 약 " + Woon(pay);
            }
            if (finish > NextPayrollDay && work.HardDeadline <= NextPayrollDay) info += "\n이번 정산 입금 불가 예상";
            return info;
        }

        // Run the real scheduler without committing forecasts or drawing a random outcome.
        public string OfferForecast(CompanyOpportunity offer)
        {
            var originalTasks = Tasks;
            var originalGroups = Groups;
            try
            {
                Tasks = new System.Collections.Generic.List<WorkTask>();
                Groups = new System.Collections.Generic.List<WorkGroup>();
                Tasks.AddRange(originalTasks);
                Groups.AddRange(originalGroups);
                var work = CreateCompanyWork(offer, CompanyOpportunityName(offer), true);
                int branches = Tasks.Count - originalTasks.Count - 2;
                return ContractForecast(work, PriorityCalendar(null, -1, 0, 0, false, true)) +
                    (branches > 1 ? "\n기획 후 구현 " + branches + "건 병렬 진행 가능 · 모두 완료 후 검수" : "") +
                    "\n연장 전 기준 · 지연 시 매일 0.5~3% 배상 및 강제 야근";
            }
            finally
            {
                Tasks = originalTasks;
                Groups = originalGroups;
            }
        }

        public string MissedSummary => "정산 주기 내 거절·만료 " + Company.MissedCount + "건 · 계약 총액 " +
            Woon(Company.MissedValue) + " (비용 차감 전)";

        private void MissContract(CompanyOpportunity offer)
        {
            if (offer.Kind != CompanyOpportunityKind.Contract) return;
            Company.MissedCount++;
            Company.MissedValue += offer.Reward;
        }

        private void PlanClientWork(WorkGroup work)
        {
            if (work.SupportCycle > 0)
            {
                if (work.SupportCycle < 3)
                {
                    work.NextSupportDay = Math.Max(Day + 1, work.SupportStartDay + 30);
                    RecordCompanyEvent(work.Name + " · 다음 유지보수 " + Date(work.NextSupportDay));
                }
                return;
            }
            // Keep aftercare independent of the market and personnel random streams.
            var roll = new CompanyRandom(Company.Seed + work.ClientId * 37 + Day * 101 + Client(work.ClientId).Deliveries);
            if (roll.Next(100) < 100 - work.FinalQuality) work.WarrantyDay = Day + 3 + roll.Next(27);
            if (roll.Next(100) < work.FinalQuality)
            {
                work.ReferralDay = Day + 5 + roll.Next(16);
                work.ReferralExpiry = work.ReferralDay + 2;
                work.OffersSupport = roll.Next(100) < 50;
            }
        }

        public CompanyOpportunity Referral(WorkGroup source)
        {
            if (source == null || source.ReferralDay <= 0 || Day < source.ReferralDay ||
                Client(source.ClientId)?.Active != true) return null;
            bool support = source.OffersSupport;
            return new CompanyOpportunity { Id = "follow-" + source.Id, ClientId = source.ClientId,
                Kind = CompanyOpportunityKind.Contract, Industry = source.CompanyIndustry, Expires = source.ReferralExpiry,
                Reward = Math.Max(1, source.RewardCredits / (support ? 5 : 2)),
                PlannedDurationDays = support ? 10 : 36, Scale = 1 };
        }

        public bool DecideReferral(WorkGroup source, bool accept)
        {
            var offer = Referral(source);
            if (IsLost || offer == null || Day > offer.Expires || PendingDelivery != null || !OwnsContract(source)) return false;
            source.ReferralDay = 0;
            string name = ClientTitle(offer.ClientId, source.OffersSupport ? "유상 유지보수 1/3" : "추가 개발");
            if (accept)
            {
                var work = CreateCompanyWork(offer, name);
                if (source.OffersSupport) { work.SupportCycle = 1; work.SupportStartDay = Day; }
            }
            else MissContract(offer);
            RecordCompanyEvent(name + (accept ? " 수락" : " 거절"));
            return true;
        }

        private void AdvanceClientWork()
        {
            int count = Groups.Count;
            for (int i = 0; i < count; i++)
            {
                WorkGroup source = Groups[i];
                if (source.NextSupportDay > 0 && source.NextSupportDay <= Day)
                {
                    source.NextSupportDay = 0;
                    if (Client(source.ClientId)?.Active == true)
                    {
                        int cycle = source.SupportCycle + 1;
                        var order = new CompanyOpportunity { Id = "support-" + source.Id, ClientId = source.ClientId,
                            Kind = CompanyOpportunityKind.Contract, Industry = source.CompanyIndustry,
                            Reward = source.RewardCredits, PlannedDurationDays = 10, Scale = 1 };
                        var renewal = CreateCompanyWork(order, ClientTitle(source.ClientId, "유상 유지보수 " + cycle + "/3"));
                        renewal.SupportCycle = cycle;
                        renewal.SupportStartDay = Day;
                        RecordCompanyEvent(renewal.Name + " 착수");
                    }
                }
                if (source.WarrantyDay > 0 && source.WarrantyDay <= Day)
                {
                    source.WarrantyDay = 0;
                    bool urgent = source.FinalQuality < 55;
                    string id = "repair-" + source.Id;
                    int deadline = Day + (urgent ? 3 : 7);
                    var repair = new WorkGroup { Id = id, CompanyOpportunityId = id, ClientId = source.ClientId,
                        CompanyIndustry = source.CompanyIndustry, CompanyKind = CompanyOpportunityKind.Maintenance,
                        Name = ClientTitle(source.ClientId, urgent ? "긴급 장애 대응" : "무상 하자보수"),
                        Priority = urgent ? 0 : Groups.Count, Urgent = urgent, Required = false, Warranty = true,
                        SoftDeadline = deadline, HardDeadline = deadline, State = WorkState.Available };
                    Groups.Add(repair);
                    Tasks.Add(new WorkTask { Id = id + "-0", GroupId = id, Name = repair.Name, Required = true,
                        RequiredRole = WorkRole.Tech, RequiredCompetencies = new[] { 0 }, MinimumCompetencies = new[] { 3 },
                        RequiredWork = urgent ? 3 : 2, Deadline = deadline, StageOpenDay = Day, State = TaskState.Available });
                    PublishNews(repair.Name, Date(deadline) + "까지 무상 대응 · 실패 시 신뢰 하락", true);
                }
                var offer = Referral(source);
                if (offer == null)
                {
                    if (source.ReferralDay > 0 && Client(source.ClientId)?.Active != true) source.ReferralDay = 0;
                    continue;
                }
                if (Day > offer.Expires)
                {
                    MissContract(offer);
                    source.ReferralDay = 0;
                    RecordCompanyEvent(source.Name + " · 후속 제안 만료");
                }
                else if (Day == source.ReferralDay)
                    PublishNews("거래처 후속 제안", source.Name + " · 경영 대시보드에서 " + Date(offer.Expires) + "까지 검토하세요.");
            }
        }
    }
}
