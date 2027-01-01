using System;
using System.Collections.Generic;

namespace ProjectW.MilestonePrototype
{
    public enum CompanyOpportunityKind { Contract, Service, Research, Grant, Loan, Investment, Training, Maintenance, Prospecting, Rival, Defense }
    public enum CompanyOpportunitySource { ExternalOffer, InternalPlan, Outbound }
    public enum CompanyServiceStage { Growth, Mature, Decline, Closed }

    [Serializable]
    public sealed class CompanyIndustry
    {
        public string Name;
        public string Contract;
        public string Service;
        public string Technology;
        public string BusinessModel = "B2B";
        public int ContractReward;
        public int DevelopmentCost;
        public int ServicePrice;
        public int ServiceCost;
        public int WorkDays;
        public int WeeklyGrowthPermille = 8;
        public int CycleAmplitude = 18;
        public int CompetitionSupply = 100;
        public int ContractCapacity = 4;
        public int ServiceExperienceRequired = 1;
        public int ServiceTechnologyRequired = 1;
        public string[] ContractStages;
        public string[] ServiceStages;
        public string[] ResearchStages;
        public int[] ContractRoles;
        public int[] ServiceRoles;
        public int[] ResearchRoles;
        public int[] ContractCompetencies;
        public int[] ServiceCompetencies;
        public int[] ResearchCompetencies;
    }

    [Serializable]
    public sealed class CompanyOffice
    {
        public string Name;
        public int Capacity;
        public int MoveCost;
        public int Rent;
        public int MoveDays;
    }

    [Serializable]
    public sealed class CompanySettings
    {
        public int InitialEmployees = 4;
        public int OpportunityInterval = 7;
        public int OpportunityChancePercent = 80;
        public int InsolvencyGraceDays = 14;
        public int LoanAmount = 500;
        public int TrainingCost = 20;
        public int MarketingCost = 50;
        public int MaintenanceCost = 30;
        public CompanyIndustry[] Industries;
        public CompanyOffice[] Offices;
        public CompanyCollaboration[] Collaborations;
    }

    [Serializable]
    public sealed class CompanyCollaboration
    {
        public string Id;
        public string Attribution;
        public string ApprovedContractName;
        public int Industry;
        public bool Approved;
        public bool Active;
    }

    [Serializable]
    public sealed class CompanyLedgerEntry
    {
        public int Day;
        public string Category;
        public int Amount;
        public int Cash;
        public int Payable;
    }

    [Serializable]
    public sealed class CompanyOpportunity
    {
        public string Id;
        public int ClientId;
        public int[] RiskClientIds;
        public string SponsoredName;
        public int BidChance;
        public ResearchPath Research;
        public int PreMoney;
        public int Dilution;
        public int FundingRevision;
        public int ClientsAtRisk;
        public string TargetServiceId;
        public string SponsorAttribution;
        public CompanyOpportunityKind Kind;
        public int Effort;
        public CompanyOpportunitySource Source;
        public int Industry;
        public int Expires;
        public int Cost;
        public int Reward;
        public int Scale = 1;
        public bool SoloJob;
        public int PlannedDurationDays;
        public int RequiredCapacity;
        public int MarketDemand;
    }

    [Serializable]
    public sealed class CompanyService
    {
        public string Id;
        public int Industry;
        public int LaunchDay;
        public int Customers;
        public int Quality = 65;
        public int Churn;
        public int Brand;
        public int Revenue;
        public int Costs;
        public CompanyServiceStage Stage;
    }

    [Serializable]
    public sealed class CompanyHistoryEntry
    {
        public string Headline;
        public string NewsDetail;
        public bool NewsRisk;
        public int Day;
        public string Description;
        public int Cash;
        public int Debt;
        public int Employees;
        public int Value;
        public int Revenue;
        public int Costs;
    }

    [Serializable]
    public sealed class ClientAccount
    {
        public int Field;
        public string Name;
        public int Mark;
        public bool Active;
        public int Deliveries;
        public int Revenue;
    }

    [Serializable]
    public sealed class CompanyState
    {
        public int MissedCount, MissedValue;
        public int RunId;
        public bool ChoosingTeam;
        public bool ChoosingPolicy;
        public bool ChoosingResearch;
        public ResearchAsset[] Research;
        public int FundingDay;
        public int Raised;
        public int[] LoanDates;
        public int[] LoanBalances;
        public int FirstUnreadNews;
        public bool BulletinRisk;
        public int FinancialRisks;
        public int BestProfit;
        public int LastProfit;
        public int ValueMilestone;
        public int LastClose;
        public int PendingContracts;
        public int PendingServiceRevenue;
        public int PendingServiceCosts;
        public int SalesMode; // 0 manual, 1 idle, otherwise interval in days
        public int SalesChannel;
        public int SalesTarget;
        public int SalesCursor;
        public int NextSalesDay;
        public bool VisitDeferred;
        public int RetreatDay, BurnoutRestDay;
        public bool AllowanceSet;
        public int RepresentativeAllowance;
        public string LeaveWarning;
        public string LeaveTaskId;
        public bool LeaveHardRisk;
        public ClientAccount[] Accounts;
        public string FoundingStory;
        public int FoundingPurpose, Direction, RecentDirection, DirectionStreak;
        public bool TeamOfferSeen, TeamOfferPending;
        public int[] Clients;
        public int NextRivalDay;
        public int LastStoryDay;
        public string[] RunStories, PeriodStories;
        public int StoryPeriod;
        public int[] StoryRollDays;
        public int Connections, NextExplorationDay, DiscoveredField, NextFounderReview;
        public bool HealthWarning, DecadeAnnounced, SaleAnnounced, ListingAnnounced;
        public int MarketCycleOffset;
        public int LastMajorDay;
        public string SalesReport;
        public int Seed;
        public int CalendarOffset;
        public string Name = "W Studio";
        public int Office;
        public int MovingTo = -1;
        public int MoveCompleteDay;
        public int Debt;
        public int Payable;
        public int InsolventSince;
        public int FounderShare = 100;
        public int NextOpportunityDay = 1;
        public int OpportunitySequence;
        public int RandomState;
        public int TaskRandomState;
        public int ProposalRandomState;
        public int PeakEmployees;
        public string EndReason;
        public int ExitProceeds;
        public string UsedCard;
        public int FirstClientFateUses;
        public int ResearchFateUses;
        public float PlaySeconds;
        public int[] Market;
        public int[] MarketSize;
        public int[] Economy;
        public int[] Competition;
        public int[] EconomyDirection;
        public int[] EconomyPhaseUntil;
        public int[] Experience;
        public int[] Portfolio;
        public int[] Technology;
        // Zero means no preference; otherwise this stores the one-based industry index so old saves remain neutral.
        public int PrimaryIndustry;
        public int DefaultEffort;
        public int ProjectEffort => DefaultEffort >= 100 && DefaultEffort <= 260 ? DefaultEffort : 100;
        public CompanyOpportunity Pending;
        public List<CompanyService> Services = new List<CompanyService>();
        public List<CompanyLedgerEntry> Ledger = new List<CompanyLedgerEntry>();
        public List<CompanyHistoryEntry> History = new List<CompanyHistoryEntry>();

        public bool Ended => !string.IsNullOrEmpty(EndReason);

        public int Next(int maximum)
        {
            RandomState = (int)((unchecked((uint)RandomState * 1664525u + 1013904223u)) & 0x7fffffffu);
            return RandomState % maximum;
        }
    }

    [Serializable]
    public sealed class CompanyRunRecord
    {
        public int RunId;
        public string Name;
        public int Days;
        public string EndReason;
        public int Value;
        public int ExitProceeds;
        public int PeakEmployees;
        public int Cash;
        public int Debt;
        public int FounderShare;
        public int Seed;
        public int CalendarOffset;
        public string UsedCard;
        public float PlaySeconds;
        public bool Displayed;
        public string Title;
        public string Description;
        public List<CompanyHistoryEntry> History;
    }

    [Serializable]
    public sealed partial class CompanyMetaProfile
    {
        public int NextRunId = 1;
        public int Currency;
        public float LifetimePlaySeconds;
        public int FirstClientCards;
        public int ResearchCards;
        public string[] DiscoveredEventIds;
        public int PendingRunId;
        public string PendingCard;
        public List<CompanyRunRecord> Records = new List<CompanyRunRecord>();
    }

    // A separate persisted stream makes a resumed company's work and hiring rolls reproducible.
    internal sealed class CompanyRandom : Random
    {
        public int State;
        public CompanyRandom(int seed) : base(seed) { State = seed; }
        public override int Next(int maxValue)
        {
            if (maxValue < 0) throw new ArgumentOutOfRangeException(nameof(maxValue));
            if (maxValue == 0) return 0;
            State = unchecked((int)((uint)State * 1664525u + 1013904223u));
            return (int)((uint)State % (uint)maxValue);
        }
        public override int Next(int minValue, int maxValue) => minValue + Next(maxValue - minValue);
    }
}
