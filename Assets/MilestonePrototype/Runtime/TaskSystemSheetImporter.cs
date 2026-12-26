using System.Collections;
using System;
using UnityEngine.Networking;

namespace ProjectW.MilestonePrototype
{
    public static class TaskSystemSheetImporter
    {
        public sealed class DownloadResult
        {
            public TaskSystemData Data;
            public string Error = string.Empty;
        }

        public const string SpreadsheetId = "1SPhlWFfMR7Vs-jUE7ug9XYwK7Cg_CDdddRvFODM-a6k";

        private sealed class SheetSpec
        {
            public readonly string Name;
            public readonly int Gid;
            public SheetSpec(string name, int gid) { Name = name; Gid = gid; }
        }

        private static readonly SheetSpec[] Specs =
        {
            new SheetSpec("10_전역설정", 1728309141),
            new SheetSpec("11_밸런스", 747421999),
            new SheetSpec("13_기업설정", 903396476),
            new SheetSpec("14_사업장", 1130550503),
            new SheetSpec("15_산업", 960590952),
            new SheetSpec("16_산업단계", 1775644273),
            new SheetSpec("17_협업콘텐츠", 1459292523),
            new SheetSpec("20_대원", 787671816),
            new SheetSpec("21_대원능력", 1112901490),
            new SheetSpec("22_대원특성", 26280965),
            new SheetSpec("23_성격", 944960200),
            new SheetSpec("24_특성정의", 300232654),
            new SheetSpec("25_채용이름", 1684284073),
            new SheetSpec("30_워크", 1866720930),
            new SheetSpec("31_워크선행", 1344498368),
            new SheetSpec("32_태스크", 1675337721),
            new SheetSpec("33_태스크능력", 2076309975),
            new SheetSpec("40_요청", 1395721714),
            new SheetSpec("41_요청명확화", 1708910931),
            new SheetSpec("42_요청가이드", 1366701778),
            new SheetSpec("43_요청작업", 244813336),
            new SheetSpec("44_요청옵션", 1452589751),
            new SheetSpec("50_이벤트", 865997809),
            new SheetSpec("51_이벤트노드", 1011461664),
            new SheetSpec("52_이벤트선택지", 1498538825),
            new SheetSpec("53_이벤트결과", 421998923),
            new SheetSpec("60_메일", 73346704),
            new SheetSpec("61_랜덤업무단어", 1847653254),
            new SheetSpec("62_도감", 342099329)
        };

        public static IEnumerator Download(DownloadResult output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            output.Data = null;
            output.Error = string.Empty;
            var tables = new SheetTable[Specs.Length];
            for (int index = 0; index < Specs.Length; index++)
            {
                SheetSpec spec = Specs[index];
                string url = "https://docs.google.com/spreadsheets/d/" + SpreadsheetId +
                             "/gviz/tq?tqx=out:csv&gid=" + spec.Gid;
                using (UnityWebRequest request = UnityWebRequest.Get(url))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        output.Error = spec.Name + " 다운로드 실패: " + request.error;
                        yield break;
                    }
                    try { tables[index] = SheetTable.Parse(spec.Name, request.downloadHandler.text); }
                    catch (Exception exception)
                    {
                        output.Error = spec.Name + " CSV 오류: " + exception.Message;
                        yield break;
                    }
                }
            }

            try
            {
                TaskSystemData imported = Import(TaskSystemDataLoader.LoadProduction(), tables);
                TaskSystemDataLoader.Validate(imported);
                output.Data = imported;
            }
            catch (Exception exception) { output.Error = exception.Message; }
        }

        public static string ParseCsvCellForTests(string csv, int row, string header)
        {
            return SheetTable.Parse("test", csv).Get(row, header);
        }

        public static TaskSystemData ImportCsvForTests(TaskSystemData baseline, string[] csv)
        {
            if (csv == null || csv.Length != Specs.Length)
                throw new ArgumentException("시트 CSV 개수가 일치하지 않습니다.", nameof(csv));
            var tables = new SheetTable[Specs.Length];
            for (int index = 0; index < Specs.Length; index++)
                tables[index] = SheetTable.Parse(Specs[index].Name, csv[index]);
            TaskSystemData imported = Import(baseline, tables);
            TaskSystemDataLoader.Validate(imported);
            return imported;
        }

        private static TaskSystemData Import(TaskSystemData baseline, SheetTable[] tables)
        {
            TaskSystemData data = TaskSystemDataLoader.Parse(TaskSystemDataLoader.Serialize(baseline));
            ApplyGlobal(data, Table(tables, "10_전역설정"));
            ApplyBalance(data, Table(tables, "11_밸런스"));
            ApplyCompany(data, tables);
            ApplyCharacters(data, tables);
            ApplyWorksAndTasks(data, tables);
            ApplyRequests(data, tables);
            ApplyEvents(data, tables);
            ApplyMail(data, Table(tables, "60_메일"));
            ApplyRandomWords(data, Table(tables, "61_랜덤업무단어"));
            ApplyCodex(data, Table(tables, "62_도감"));
            return data;
        }

        private static SheetTable Table(SheetTable[] tables, string name)
        {
            for (int i = 0; i < tables.Length; i++) if (tables[i].Name == name) return tables[i];
            throw new InvalidOperationException("필수 시트가 없습니다: " + name);
        }

        private static void ApplyGlobal(TaskSystemData data, SheetTable table)
        {
            for (int row = 1; row < table.Rows; row++)
            {
                string key = table.Get(row, "Key");
                if (key == "SchemaVersion") data.SchemaVersion = Int(table, row, "CurrentValue");
                else if (key == "CampaignEndDay") data.CampaignEndDay = Int(table, row, "CurrentValue");
                else if (key == "MidpointReviewDay") data.MidpointReviewDay = Int(table, row, "CurrentValue");
                else if (key == "StartingResources") data.StartingResources = Int(table, row, "CurrentValue");
            }
        }

        private static void ApplyBalance(TaskSystemData data, SheetTable table)
        {
            string json = "{\"SchemaVersion\":1,\"Balance\":{";
            bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                string key = table.Get(row, "Key");
                string value = table.Get(row, "CurrentValue");
                if (string.IsNullOrWhiteSpace(key)) continue;
                if (!first) json += ",";
                json += Quote(key) + ":" + Number(value, table.Name, row, "CurrentValue");
                first = false;
            }
            TaskSystemData transfer = TaskSystemDataLoader.ParseUnchecked(json + "}}");
            if (transfer.Balance == null) throw new InvalidOperationException("11_밸런스에 유효한 값이 없습니다.");
            data.Balance = transfer.Balance;
        }

        private static void ApplyCompany(TaskSystemData data, SheetTable[] tables)
        {
            SheetTable settings = Table(tables, "13_기업설정");
            SheetTable offices = Table(tables, "14_사업장");
            SheetTable industries = Table(tables, "15_산업");
            SheetTable stages = Table(tables, "16_산업단계");
            SheetTable collaborations = Table(tables, "17_협업콘텐츠");
            string company = "{";
            bool first = true;
            for (int row = 1; row < settings.Rows; row++)
            {
                string key = settings.Get(row, "Key");
                if (string.IsNullOrWhiteSpace(key)) continue;
                Add(ref company, ref first, key, Number(settings.Get(row, "CurrentValue"), settings.Name, row, "CurrentValue"));
            }
            Add(ref company, ref first, "Offices", BuildOffices(offices));
            Add(ref company, ref first, "Industries", BuildIndustries(industries, stages));
            Add(ref company, ref first, "Collaborations", BuildCollaborations(collaborations, industries));
            TaskSystemData transfer = TaskSystemDataLoader.ParseUnchecked("{\"SchemaVersion\":1,\"Company\":" + company + "}}");
            data.Company = transfer.Company;
        }

        private static string BuildOffices(SheetTable table)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "Name")) continue;
                string item = "{"; bool p = true;
                AddText(ref item, ref p, "Name", table.Get(row, "Name"));
                AddNumber(ref item, ref p, "Capacity", table, row);
                AddNumber(ref item, ref p, "MoveCost", table, row);
                AddNumber(ref item, ref p, "Rent", table, row);
                AddNumber(ref item, ref p, "MoveDays", table, row);
                AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static string BuildIndustries(SheetTable industries, SheetTable stages)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < industries.Rows; row++)
            {
                if (!industries.Include(row, "IndustryId")) continue;
                string id = industries.Get(row, "IndustryId");
                string item = "{"; bool p = true;
                string[] texts = { "Name", "BusinessModel", "Contract", "Service", "Technology" };
                for (int i = 0; i < texts.Length; i++) AddText(ref item, ref p, texts[i], industries.Get(row, texts[i]));
                string[] numbers = { "ContractReward", "DevelopmentCost", "ServicePrice", "ServiceCost", "WorkDays", "WeeklyGrowthPermille", "CycleAmplitude", "CompetitionSupply", "ContractCapacity", "ServiceExperienceRequired", "ServiceTechnologyRequired" };
                for (int i = 0; i < numbers.Length; i++) AddNumber(ref item, ref p, numbers[i], industries, row);
                string[] flows = { "Contract", "Service", "Research" };
                for (int i = 0; i < flows.Length; i++)
                {
                    Add(ref item, ref p, flows[i] + "Stages", StageArray(stages, id, flows[i], "StageName", false));
                    Add(ref item, ref p, flows[i] + "Roles", StageArray(stages, id, flows[i], "Role", true));
                    Add(ref item, ref p, flows[i] + "Competencies", StageArray(stages, id, flows[i], "CompetencyIndex", true));
                }
                AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static string StageArray(SheetTable table, string industryId, string flow, string column, bool numeric)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "IndustryId") || table.Get(row, "IndustryId") != industryId || table.Get(row, "FlowType") != flow) continue;
                string value = table.Get(row, column);
                if (column == "Role") value = EnumValue(value, "WorkRole", table.Name, row, column);
                else value = numeric ? Number(value, table.Name, row, column) : Quote(value);
                AppendItem(ref result, ref first, value);
            }
            return result + "]";
        }

        private static string BuildCollaborations(SheetTable table, SheetTable industries)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "CollaborationId")) continue;
                string item = "{"; bool p = true;
                AddText(ref item, ref p, "Id", table.Get(row, "CollaborationId"));
                AddText(ref item, ref p, "Attribution", table.Get(row, "Attribution"));
                AddText(ref item, ref p, "ApprovedContractName", table.Get(row, "ApprovedContractName"));
                Add(ref item, ref p, "Industry", IndustryIndex(industries, table.Get(row, "IndustryId")).ToString());
                Add(ref item, ref p, "Approved", Bool(table.Get(row, "Approved")));
                Add(ref item, ref p, "Active", Bool(table.Get(row, "Active")));
                AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static int IndustryIndex(SheetTable industries, string id)
        {
            int index = 0;
            for (int row = 1; row < industries.Rows; row++)
                if (industries.Include(row, "IndustryId"))
                {
                    if (industries.Get(row, "IndustryId") == id) return index;
                    index++;
                }
            throw new InvalidOperationException("알 수 없는 IndustryId: " + id);
        }

        private static void ApplyCharacters(TaskSystemData data, SheetTable[] tables)
        {
            SheetTable crew = Table(tables, "20_대원"), competencies = Table(tables, "21_대원능력"), perks = Table(tables, "22_대원특성");
            SheetTable personalities = Table(tables, "23_성격"), definitions = Table(tables, "24_특성정의"), names = Table(tables, "25_채용이름");
            string json = "{\"SchemaVersion\":1,\"Crew\":["; bool first = true;
            for (int row = 1; row < crew.Rows; row++)
            {
                if (!crew.Include(row, "CrewId")) continue;
                string id = crew.Get(row, "CrewId"), item = "{"; bool p = true;
                AddText(ref item, ref p, "Id", id); AddText(ref item, ref p, "Name", crew.Get(row, "Name"));
                AddText(ref item, ref p, "PortraitLabel", crew.Get(row, "PortraitLabel")); AddText(ref item, ref p, "PortraitAddress", crew.Get(row, "PortraitAddress"));
                AddNumber(ref item, ref p, "PortraitVersion", crew, row); AddNumber(ref item, ref p, "PortraitSeed", crew, row);
                AddText(ref item, ref p, "Personality", crew.Get(row, "Personality")); AddText(ref item, ref p, "Memo", crew.Get(row, "Memo"));
                Add(ref item, ref p, "Perks", LinkedText(perks, "CrewId", id, "PerkName"));
                Add(ref item, ref p, "Specialty", EnumValue(crew.Get(row, "Specialty"), "WorkRole", crew.Name, row, "Specialty"));
                string[] nums = { "Skill", "Trust", "Pride", "Authority", "DailyOutput" };
                for (int i = 0; i < nums.Length; i++) AddNumber(ref item, ref p, nums[i], crew, row);
                Add(ref item, ref p, "Competencies", CrewCompetencies(competencies, id));
                AppendItem(ref json, ref first, item + "}");
            }
            json += "],\"PersonalityDefinitions\":" + FlatArray(personalities, new[] { "Name" }, new[] { "Pace", "Risk", "Flexibility", "Sociability", "Empathy" }, null);
            json += ",\"PerkDefinitions\":" + FlatArray(definitions, new[] { "Name", "Description" }, new[] { "IncidentStartMultiplier", "IncidentHalfMultiplier", "IncidentCompleteMultiplier", "FatigueCostMultiplier", "RestRecoveryMultiplier", "WeekendRecoveryMultiplier" }, null);
            json += ",\"RecruitmentFamilyNames\":" + FilteredText(names, "NameType", "Family", "Name");
            json += ",\"RecruitmentGivenNames\":" + FilteredText(names, "NameType", "Given", "Name") + "}";
            TaskSystemData transfer = TaskSystemDataLoader.ParseUnchecked(json);
            data.Crew = transfer.Crew; data.PersonalityDefinitions = transfer.PersonalityDefinitions; data.PerkDefinitions = transfer.PerkDefinitions;
            data.RecruitmentFamilyNames = transfer.RecruitmentFamilyNames; data.RecruitmentGivenNames = transfer.RecruitmentGivenNames;
        }

        private static string CrewCompetencies(SheetTable table, string id)
        {
            string result = "[";
            for (int index = 0; index < CrewMember.CompetencyCount; index++)
            {
                if (index > 0) result += ",";
                bool found = false;
                for (int row = 1; row < table.Rows; row++)
                    if (table.Include(row, "CrewId") && table.Get(row, "CrewId") == id &&
                        table.Get(row, "CompetencyIndex") == index.ToString())
                    { result += Number(table.Get(row, "Value"), table.Name, row, "Value"); found = true; break; }
                if (!found) throw new InvalidOperationException(id + "의 역량 " + index + " 값이 없습니다.");
            }
            return result + "]";
        }

        private static void ApplyWorksAndTasks(TaskSystemData data, SheetTable[] tables)
        {
            SheetTable works = Table(tables, "30_워크"), predecessors = Table(tables, "31_워크선행");
            SheetTable tasks = Table(tables, "32_태스크"), competencies = Table(tables, "33_태스크능력");
            string json = "{\"SchemaVersion\":1,\"Works\":["; bool first = true;
            for (int row = 1; row < works.Rows; row++)
            {
                if (!works.Include(row, "WorkId")) continue;
                string id = works.Get(row, "WorkId"), item = "{"; bool p = true;
                AddText(ref item, ref p, "Id", id); AddText(ref item, ref p, "Name", works.Get(row, "Name"));
                string[] nums = { "RevealDay", "SoftDeadline", "HardDeadline", "RewardCredits", "SoftPenaltyCredits", "HardPenaltyCredits" };
                for (int i = 0; i < nums.Length; i++) AddNumber(ref item, ref p, nums[i], works, row);
                Add(ref item, ref p, "Required", Bool(works.Get(row, "Required")));
                Add(ref item, ref p, "PredecessorIds", LinkedText(predecessors, "WorkId", id, "PredecessorWorkId"));
                AppendItem(ref json, ref first, item + "}");
            }
            json += "],\"Tasks\":["; first = true;
            for (int row = 1; row < tasks.Rows; row++)
            {
                if (!tasks.Include(row, "TaskId")) continue;
                string id = tasks.Get(row, "TaskId"), item = "{"; bool p = true;
                AddText(ref item, ref p, "Id", id); AddText(ref item, ref p, "GroupId", tasks.Get(row, "WorkId")); AddText(ref item, ref p, "Name", tasks.Get(row, "Name"));
                Add(ref item, ref p, "Kind", EnumValue(tasks.Get(row, "Kind"), "TaskKind", tasks.Name, row, "Kind"));
                Add(ref item, ref p, "RequiredRole", EnumValue(tasks.Get(row, "RequiredRole"), "WorkRole", tasks.Name, row, "RequiredRole"));
                Add(ref item, ref p, "RequiredCompetencies", LinkedNumbers(competencies, "TaskId", id, "CompetencyIndex"));
                AddNumber(ref item, ref p, "RequiredWork", tasks, row); Add(ref item, ref p, "Required", Bool(tasks.Get(row, "Required")));
                AddText(ref item, ref p, "PrerequisiteId", tasks.Get(row, "PrerequisiteTaskId"));
                Add(ref item, ref p, "AssignedCharacter", Number(tasks.Get(row, "AssignedCharacterInitial"), tasks.Name, row, "AssignedCharacterInitial"));
                Add(ref item, ref p, "Risk", EnumValue(tasks.Get(row, "Risk"), "RiskLevel", tasks.Name, row, "Risk"));
                Add(ref item, ref p, "Importance", EnumValue(tasks.Get(row, "Importance"), "ImportanceLevel", tasks.Name, row, "Importance"));
                AddNumber(ref item, ref p, "Difficulty", tasks, row); AppendItem(ref json, ref first, item + "}");
            }
            TaskSystemData transfer = TaskSystemDataLoader.ParseUnchecked(json + "]}"); data.Works = transfer.Works; data.Tasks = transfer.Tasks;
        }

        private static void ApplyRequests(TaskSystemData data, SheetTable[] tables)
        {
            SheetTable requests = Table(tables, "40_요청"), clarifications = Table(tables, "41_요청명확화"), guidance = Table(tables, "42_요청가이드");
            SheetTable tasks = Table(tables, "43_요청작업"), options = Table(tables, "44_요청옵션");
            string json = "{\"SchemaVersion\":1,\"StakeholderRequests\":["; bool first = true;
            for (int row = 1; row < requests.Rows; row++)
            {
                if (!requests.Include(row, "RequestId")) continue;
                string id = requests.Get(row, "RequestId"), item = "{"; bool p = true;
                AddText(ref item, ref p, "Id", id); string[] texts = { "MailId", "Stakeholder", "ProjectName", "Brief" };
                for (int i = 0; i < texts.Length; i++) AddText(ref item, ref p, texts[i], requests.Get(row, texts[i]));
                string[] nums = { "PlannedWeeks", "SoftDeadlineDays", "HardDeadlineDays", "InitialClarity", "PlanAcceptanceScore", "MaxPlanRejections", "PlanReviewMinDays", "PlanReviewMaxDays", "LateScoreMultiplier", "MinimumSelectedTasks" };
                for (int i = 0; i < nums.Length; i++) AddNumber(ref item, ref p, nums[i], requests, row);
                Add(ref item, ref p, "Clarifications", ChildObjects(clarifications, "RequestId", id, new[] { "ClarificationId:Id", "Name" }, new[] { "LeadDays", "ClarityGain" }, null));
                Add(ref item, ref p, "Guidance", ChildObjects(guidance, "RequestId", id, new[] { "Text" }, new[] { "MinimumClarity" }, null));
                Add(ref item, ref p, "Tasks", RequestTasks(tasks, options, id)); AppendItem(ref json, ref first, item + "}");
            }
            TaskSystemData transfer = TaskSystemDataLoader.ParseUnchecked(json + "]}"); data.StakeholderRequests = transfer.StakeholderRequests;
        }

        private static string RequestTasks(SheetTable table, SheetTable options, string requestId)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "TaskId") || table.Get(row, "RequestId") != requestId) continue;
                string id = table.Get(row, "TaskId"), item = "{"; bool p = true;
                AddText(ref item, ref p, "Id", id); AddText(ref item, ref p, "Name", table.Get(row, "Name")); AddText(ref item, ref p, "Description", table.Get(row, "Description"));
                Add(ref item, ref p, "DefaultIncluded", Bool(table.Get(row, "DefaultIncluded"))); Add(ref item, ref p, "TargetIncluded", Bool(table.Get(row, "TargetIncluded")));
                AddNumber(ref item, ref p, "ContributionWeight", table, row); Add(ref item, ref p, "RequiredRole", EnumValue(table.Get(row, "RequiredRole"), "WorkRole", table.Name, row, "RequiredRole"));
                Add(ref item, ref p, "RequiredCompetencies", Delimited(table.Get(row, "RequiredCompetencyIndices"), true));
                Add(ref item, ref p, "MinimumCompetencies", Delimited(table.Get(row, "MinimumCompetencies"), true)); AddNumber(ref item, ref p, "RequiredWork", table, row);
                Add(ref item, ref p, "TargetIntentTags", Delimited(table.Get(row, "TargetIntentTags"), false)); Add(ref item, ref p, "RequiredInformation", Delimited(table.Get(row, "RequiredInformation"), false));
                Add(ref item, ref p, "Options", RequestOptions(options, requestId, id)); AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static string RequestOptions(SheetTable table, string requestId, string taskId)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "OptionId") || table.Get(row, "RequestId") != requestId || table.Get(row, "TaskId") != taskId) continue;
                string item = "{"; bool p = true; AddText(ref item, ref p, "Id", table.Get(row, "OptionId")); AddText(ref item, ref p, "Name", table.Get(row, "Name")); AddText(ref item, ref p, "Description", table.Get(row, "Description"));
                AddNumber(ref item, ref p, "AdditionalWork", table, row); Add(ref item, ref p, "TargetIncluded", Bool(table.Get(row, "TargetIncluded")));
                Add(ref item, ref p, "RequiredInformation", Delimited(table.Get(row, "RequiredInformation"), false)); Add(ref item, ref p, "RiskNotes", Delimited(table.Get(row, "RiskNotesOrIntentTags"), false));
                Add(ref item, ref p, "ConflictingOptionIds", Delimited(table.Get(row, "ConflictingOptionIds"), false));
                AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static void ApplyEvents(TaskSystemData data, SheetTable[] tables)
        {
            SheetTable events = Table(tables, "50_이벤트"), nodes = Table(tables, "51_이벤트노드"), choices = Table(tables, "52_이벤트선택지"), outcomes = Table(tables, "53_이벤트결과");
            string json = "{\"SchemaVersion\":1,\"CriticalEvents\":["; bool first = true;
            for (int row = 1; row < events.Rows; row++)
            {
                if (!events.Include(row, "EventId")) continue;
                string id = events.Get(row, "EventId"), item = "{"; bool p = true; AddText(ref item, ref p, "Id", id); AddNumber(ref item, ref p, "StartDay", events, row); AddText(ref item, ref p, "FirstNodeId", events.Get(row, "FirstNodeId"));
                Add(ref item, ref p, "Nodes", EventNodes(nodes, choices, outcomes, id)); AppendItem(ref json, ref first, item + "}");
            }
            TaskSystemData transfer = TaskSystemDataLoader.ParseUnchecked(json + "]}"); data.CriticalEvents = transfer.CriticalEvents;
        }

        private static string EventNodes(SheetTable nodes, SheetTable choices, SheetTable outcomes, string eventId)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < nodes.Rows; row++)
            {
                if (!nodes.Include(row, "NodeId") || nodes.Get(row, "EventId") != eventId) continue;
                string id = nodes.Get(row, "NodeId"), item = "{"; bool p = true; AddText(ref item, ref p, "Id", id); AddText(ref item, ref p, "From", nodes.Get(row, "From")); AddText(ref item, ref p, "Subject", nodes.Get(row, "Subject")); AddText(ref item, ref p, "Body", nodes.Get(row, "Body"));
                Add(ref item, ref p, "Risk", EnumValue(nodes.Get(row, "Risk"), "RiskLevel", nodes.Name, row, "Risk")); Add(ref item, ref p, "Choices", EventChoices(choices, outcomes, eventId, id)); AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static string EventChoices(SheetTable choices, SheetTable outcomes, string eventId, string nodeId)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < choices.Rows; row++)
            {
                if (!choices.Include(row, "ChoiceId") || choices.Get(row, "EventId") != eventId || choices.Get(row, "NodeId") != nodeId) continue;
                string id = choices.Get(row, "ChoiceId"), item = "{"; bool p = true; AddText(ref item, ref p, "Id", id); AddText(ref item, ref p, "Text", choices.Get(row, "Text")); AddText(ref item, ref p, "Forecast", choices.Get(row, "Forecast"));
                Add(ref item, ref p, "Outcomes", ChildObjects(outcomes, "ChoiceId", id, new[] { "Text", "NextNodeId" }, new[] { "Weight", "ResourceDelta", "CrewIndex", "FatigueDelta", "SuccessChanceDelta" }, null)); AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static void ApplyMail(TaskSystemData data, SheetTable table)
        {
            string json = "{\"SchemaVersion\":1,\"Mail\":["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "MailId")) continue;
                string item = "{"; bool p = true; AddText(ref item, ref p, "Id", table.Get(row, "MailId"));
                string[] texts = { "From", "Subject", "Body", "Instruction", "TargetTaskId", "TargetWorkId", "CriticalEventId", "CriticalNodeId", "StakeholderRequestId" };
                for (int i = 0; i < texts.Length; i++) AddText(ref item, ref p, texts[i], table.Get(row, texts[i]));
                string[] nums = { "ArrivalDay", "DeadlineDelta", "ResourceDelta" }; for (int i = 0; i < nums.Length; i++) AddNumber(ref item, ref p, nums[i], table, row);
                Add(ref item, ref p, "Risk", EnumValue(table.Get(row, "Risk"), "RiskLevel", table.Name, row, "Risk"));
                string[] bools = { "InitialRead:Read", "InitialResolved:Resolved", "ActivatesWork", "IsCritical", "IsMedicalReport" };
                for (int i = 0; i < bools.Length; i++) { string[] map = bools[i].Split(':'); Add(ref item, ref p, map.Length > 1 ? map[1] : map[0], Bool(table.Get(row, map[0]))); }
                Add(ref item, ref p, "MedicalResults", "[]"); AppendItem(ref json, ref first, item + "}");
            }
            TaskSystemData transfer = TaskSystemDataLoader.ParseUnchecked(json + "]}"); data.Mail = transfer.Mail;
        }

        private static void ApplyRandomWords(TaskSystemData data, SheetTable table)
        {
            string json = "{\"SchemaVersion\":1,\"RandomTaskWords\":{";
            json += "\"Adjectives\":" + RandomArray(table, "Adjective") + ",\"Actions\":" + RandomArray(table, "Action") + ",\"Targets\":" + RandomArray(table, "Target") + "}}";
            data.RandomTaskWords = TaskSystemDataLoader.ParseUnchecked(json).RandomTaskWords;
        }

        private static string RandomArray(SheetTable table, string type)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "WordId") || table.Get(row, "WordType") != type) continue;
                string item = "{"; bool p = true; AddText(ref item, ref p, "Id", table.Get(row, "WordId")); AddText(ref item, ref p, "Text", table.Get(row, "Text"));
                if (type == "Adjective") Add(ref item, ref p, "Risk", Number(table.Get(row, "Risk"), table.Name, row, "Risk"));
                else { Add(ref item, ref p, "Role", EnumValue(table.Get(row, "Role"), "WorkRole", table.Name, row, "Role")); Add(ref item, ref p, "RequiredCompetencies", Delimited(table.Get(row, "RequiredCompetencyIndices"), true)); }
                AddNumber(ref item, ref p, "Difficulty", table, row); AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static void ApplyCodex(TaskSystemData data, SheetTable table)
        {
            string json = "{\"SchemaVersion\":1,\"Codex\":["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, "CodexId")) continue;
                string item = "{"; bool p = true; AddText(ref item, ref p, "Id", table.Get(row, "CodexId")); AddText(ref item, ref p, "Category", table.Get(row, "Category")); AddText(ref item, ref p, "Name", table.Get(row, "Name")); AddText(ref item, ref p, "Description", table.Get(row, "Description")); AppendItem(ref json, ref first, item + "}");
            }
            data.Codex = TaskSystemDataLoader.ParseUnchecked(json + "]}").Codex;
        }

        private static string FlatArray(SheetTable table, string[] textColumns, string[] numberColumns, string[] boolColumns)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, textColumns[0])) continue;
                string item = "{"; bool p = true;
                for (int i = 0; i < textColumns.Length; i++) AddText(ref item, ref p, textColumns[i], table.Get(row, textColumns[i]));
                for (int i = 0; i < numberColumns.Length; i++) AddNumber(ref item, ref p, numberColumns[i], table, row);
                if (boolColumns != null) for (int i = 0; i < boolColumns.Length; i++) Add(ref item, ref p, boolColumns[i], Bool(table.Get(row, boolColumns[i])));
                AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static string ChildObjects(SheetTable table, string parentColumn, string parentId, string[] textMappings, string[] numberColumns, string[] boolColumns)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++)
            {
                if (!table.Include(row, parentColumn) || table.Get(row, parentColumn) != parentId) continue;
                string item = "{"; bool p = true;
                for (int i = 0; i < textMappings.Length; i++) { string[] map = textMappings[i].Split(':'); AddText(ref item, ref p, map.Length > 1 ? map[1] : map[0], table.Get(row, map[0])); }
                for (int i = 0; i < numberColumns.Length; i++) AddNumber(ref item, ref p, numberColumns[i], table, row);
                if (boolColumns != null) for (int i = 0; i < boolColumns.Length; i++) Add(ref item, ref p, boolColumns[i], Bool(table.Get(row, boolColumns[i])));
                AppendItem(ref result, ref first, item + "}");
            }
            return result + "]";
        }

        private static string FilteredText(SheetTable table, string filterColumn, string filterValue, string valueColumn)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++) if (table.Include(row, valueColumn) && table.Get(row, filterColumn) == filterValue) AppendItem(ref result, ref first, Quote(table.Get(row, valueColumn)));
            return result + "]";
        }

        private static string LinkedText(SheetTable table, string parentColumn, string parentId, string valueColumn)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++) if (table.Include(row, valueColumn) && table.Get(row, parentColumn) == parentId) AppendItem(ref result, ref first, Quote(table.Get(row, valueColumn)));
            return result + "]";
        }

        private static string LinkedNumbers(SheetTable table, string parentColumn, string parentId, string valueColumn)
        {
            string result = "["; bool first = true;
            for (int row = 1; row < table.Rows; row++) if (table.Include(row, valueColumn) && table.Get(row, parentColumn) == parentId) AppendItem(ref result, ref first, Number(table.Get(row, valueColumn), table.Name, row, valueColumn));
            return result + "]";
        }

        private static string Delimited(string value, bool numeric)
        {
            if (string.IsNullOrWhiteSpace(value)) return "[]";
            string[] values = value.Split(';'); string result = "["; bool first = true;
            for (int i = 0; i < values.Length; i++)
            {
                string item = values[i].Trim(); if (item.Length == 0) continue;
                AppendItem(ref result, ref first, numeric ? Number(item, "목록", i, "값") : Quote(item));
            }
            return result + "]";
        }

        private static string EnumValue(string value, string kind, string sheet, int row, string column)
        {
            int parsed; if (int.TryParse(value, out parsed)) return parsed.ToString();
            string[] values = kind == "WorkRole" ? new[] { "Tech", "Analysis", "Management", "Adaptation" } : kind == "TaskKind" ? new[] { "Milestone", "SideMission", "Recovery", "Regeneration" } : new[] { "Low", "Medium", "High" };
            for (int i = 0; i < values.Length; i++) if (values[i] == value) return i.ToString();
            throw new InvalidOperationException(sheet + " " + (row + 1) + "행 " + column + " 값이 유효하지 않습니다: " + value);
        }

        private static void AddNumber(ref string json, ref bool first, string name, SheetTable table, int row) => Add(ref json, ref first, name, Number(table.Get(row, name), table.Name, row, name));
        private static void AddText(ref string json, ref bool first, string name, string value) => Add(ref json, ref first, name, Quote(value));
        private static void Add(ref string json, ref bool first, string name, string value) { if (!first) json += ","; json += Quote(name) + ":" + value; first = false; }
        private static void AppendItem(ref string json, ref bool first, string value) { if (!first) json += ","; json += value; first = false; }
        private static string Number(string value, string sheet, int row, string column) { double parsed; if (!double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed)) throw new InvalidOperationException(sheet + " " + (row + 1) + "행 " + column + " 숫자가 유효하지 않습니다: " + value); return value; }
        private static string Bool(string value) { bool parsed; if (bool.TryParse(value, out parsed)) return parsed ? "true" : "false"; if (value == "1") return "true"; if (value == "0" || string.IsNullOrWhiteSpace(value)) return "false"; throw new InvalidOperationException("불리언 값이 유효하지 않습니다: " + value); }
        private static int Int(SheetTable table, int row, string column) { int value; if (!int.TryParse(table.Get(row, column), out value)) throw new InvalidOperationException(table.Name + " " + (row + 1) + "행 " + column + " 정수가 유효하지 않습니다."); return value; }
        private static string Quote(string value) => "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";

        private sealed class SheetTable
        {
            public readonly string Name; public readonly int Rows; private readonly int columns; private readonly string[] cells;
            private SheetTable(string name, int rows, int columns, string[] cellsValue) { Name = name; Rows = rows; this.columns = columns; cells = cellsValue; }
            public string Get(int row, string header) { int column = Header(header); return column < 0 || row < 0 || row >= Rows ? string.Empty : cells[row * columns + column]; }
            public bool Include(int row, string idColumn) { string status = Get(row, "AuthoringStatus"); return !string.IsNullOrWhiteSpace(Get(row, idColumn)) && (string.IsNullOrWhiteSpace(status) || status == "Approved"); }
            private int Header(string name) { for (int column = 0; column < columns; column++) if (cells[column] == name) return column; return -1; }

            public static SheetTable Parse(string name, string csv)
            {
                if (string.IsNullOrEmpty(csv)) throw new InvalidOperationException("응답이 비어 있습니다.");
                int columns = CountColumns(csv), rows = CountRows(csv); var cells = new string[rows * columns];
                int row = 0, column = 0; bool quoted = false; string value = string.Empty;
                for (int i = 0; i <= csv.Length; i++)
                {
                    char ch = i < csv.Length ? csv[i] : '\n';
                    if (ch == '"')
                    {
                        if (quoted && i + 1 < csv.Length && csv[i + 1] == '"') { value += '"'; i++; }
                        else quoted = !quoted;
                    }
                    else if (!quoted && (ch == ',' || ch == '\n' || ch == '\r'))
                    {
                        if (row < rows && column < columns) cells[row * columns + column] = value;
                        value = string.Empty; column++;
                        if (ch == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                        if (ch != ',') { row++; column = 0; }
                    }
                    else value += ch;
                }
                return new SheetTable(name, rows, columns, cells);
            }

            private static int CountColumns(string csv)
            {
                int columns = 1; bool quoted = false;
                for (int i = 0; i < csv.Length; i++) { char ch = csv[i]; if (ch == '"') { if (quoted && i + 1 < csv.Length && csv[i + 1] == '"') i++; else quoted = !quoted; } else if (!quoted && ch == ',') columns++; else if (!quoted && (ch == '\r' || ch == '\n')) break; }
                return columns;
            }

            private static int CountRows(string csv)
            {
                int rows = 0; bool quoted = false;
                for (int i = 0; i < csv.Length; i++) { char ch = csv[i]; if (ch == '"') { if (quoted && i + 1 < csv.Length && csv[i + 1] == '"') i++; else quoted = !quoted; } else if (!quoted && (ch == '\r' || ch == '\n')) { rows++; if (ch == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++; } }
                if (csv.Length > 0 && csv[csv.Length - 1] != '\r' && csv[csv.Length - 1] != '\n') rows++;
                return rows;
            }
        }
    }
}
