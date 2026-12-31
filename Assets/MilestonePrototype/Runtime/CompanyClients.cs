using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class MilestoneSimulation
    {
        // One-based keys remain stable after a client leaves. Old saves have key zero.
        public ClientAccount Client(int id) => id > 0 && Company?.Accounts != null && id <= Company.Accounts.Length
            ? Company.Accounts[id - 1] : null;

        private static readonly string[] Brands = {
            "모아마켓", "픽앤바이", "소담상점", "온리카트",
            "블루웨이", "넥스트허브", "한결운송", "이음택배",
            "픽셀포지", "문래빗 스튜디오", "레벨나인", "플레이버드",
            "루멘웍스", "프리즘랩", "오브제 디자인", "팔레트웍스"
        };

        private static readonly string[] BrandPrefixes = { "", "새봄", "한빛", "해솔", "다온", "바른", "여울", "나루" };

        private int NewClient(int field, bool active)
        {
            ClientAccount[] old = Company.Accounts;
            int count = old == null ? 0 : old.Length;
            int serial = 0;
            var accounts = new ClientAccount[count + 1];
            for (int i = 0; i < count; i++)
            {
                accounts[i] = old[i];
                if (old[i].Field == field) serial++;
            }
            int variant = (serial + (Company.Seed & 3)) % 4;
            int mark = field * 2 + variant % 2;
            string name = field < 4 ? Brands[field * 4 + variant] : CompanyRules.Industries[field].Name + " 파트너 " + (serial + 1);
            if (field < 4)
            {
                name = BrandPrefixes[serial / 4 % BrandPrefixes.Length] + name;
                int cycle = serial / (4 * BrandPrefixes.Length);
                if (cycle > 0) name += " " + (cycle + 1);
            }
            accounts[count] = new ClientAccount { Field = field, Name = name, Mark = mark, Active = active };
            Company.Accounts = accounts;
            return count + 1;
        }

        private int[] ActiveClients(int field, int limit)
        {
            int count = 0;
            if (Company.Accounts != null)
                foreach (ClientAccount account in Company.Accounts)
                    if (account.Field == field && account.Active) count++;
            while (count < Company.Clients[field])
            {
                NewClient(field, true);
                count++;
            }
            var ids = new int[Math.Min(limit, Company.Clients[field])];
            int next = 0;
            for (int i = 0; next < ids.Length; i++)
                if (Company.Accounts[i].Field == field && Company.Accounts[i].Active) ids[next++] = i + 1;
            return ids;
        }

        private void RestoreClients()
        {
            for (int field = 0; field < Company.Clients.Length; field++)
                if (Company.Clients[field] > 0) ActiveClients(field, 0);
            CompanyOpportunity pending = Company.Pending;
            if (pending != null)
            {
                IdentifyClient(pending);
                if (pending.Kind == CompanyOpportunityKind.Rival && string.IsNullOrEmpty(pending.TargetServiceId) &&
                    (pending.RiskClientIds == null || pending.RiskClientIds.Length == 0))
                    pending.RiskClientIds = ActiveClients(pending.Industry, pending.ClientsAtRisk);
            }
            foreach (WorkGroup work in Groups)
            {
                if (work.CompanyIndustry < 0 || work.State == WorkState.Complete || work.State == WorkState.Failed) continue;
                if (work.CompanyKind == CompanyOpportunityKind.Contract && work.ClientId == 0)
                {
                    work.ClientId = NewClient(work.CompanyIndustry, false);
                    work.Name = ClientTitle(work.ClientId, work.Name);
                }
                if (work.CompanyKind == CompanyOpportunityKind.Defense && string.IsNullOrEmpty(work.DefenseServiceId) &&
                    (work.RiskClientIds == null || work.RiskClientIds.Length == 0))
                    work.RiskClientIds = ActiveClients(work.CompanyIndustry, work.ClientsAtRisk);
            }
        }

        private void IdentifyClient(CompanyOpportunity offer)
        {
            if (offer.Kind != CompanyOpportunityKind.Contract || offer.ClientId != 0 ||
                offer.Industry < 0 || offer.Industry >= Company.Clients.Length) return;
            int field = offer.Industry;
            // Do not consume the economic or bidding random streams.
            int sequence = Company.OpportunitySequence;
            if (Company.Clients[field] > 0 && sequence % 3 == 0)
            {
                int[] ids = ActiveClients(field, Company.Clients[field]);
                offer.ClientId = ids[(sequence / 3) % ids.Length];
            }
            else offer.ClientId = NewClient(field, false);
        }

        private string ClientTitle(int id, string project) =>
            Client(id) == null ? project : Client(id).Name + " · " + project;

        private void DeliverContract(WorkGroup work)
        {
            if (Client(work.ClientId) == null) work.ClientId = NewClient(work.CompanyIndustry, false);
            ClientAccount account = Client(work.ClientId);
            if (work.LateDays < 15)
            {
                if (!account.Active) Company.Clients[account.Field]++;
                account.Active = true;
                PlanClientWork(work);
            }
            account.Deliveries++;
            account.Revenue += work.RewardCredits;
            Mail.Add(new MailEvent { Id = "delivery-" + work.Id, ClientId = work.ClientId,
                From = account.Name, Subject = "납품 확인 · " + work.Name, ArrivalDay = Day,
                Body = "납품을 확인했습니다. 계약 대금 " + Woon(work.RewardCredits) + "은 " + Date(NextPayrollDay) + "에 지급 예정입니다.",
                Resolved = true });
        }
    }

    internal sealed class ClientMark : VisualElement
    {
        private readonly int mark;
        public ClientMark(int mark)
        {
            this.mark = mark;
            AddToClassList("client-mark");
            AddToClassList("client-mark-" + mark);
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            p.strokeColor = resolvedStyle.color;
            p.lineWidth = 1.9f;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            void M(float x, float y) => p.MoveTo(new Vector2(x, y));
            void L(float x, float y) => p.LineTo(new Vector2(x, y));
            switch (mark)
            {
                case 0: // shopping bag
                    M(5,8); L(19,8); L(21,21); L(3,21); p.ClosePath();
                    M(8,10); L(8,6); p.QuadraticCurveTo(new Vector2(12,-1), new Vector2(16,6)); L(16,10); break;
                case 1: // tag
                    M(3,3); L(13,3); L(22,12); L(12,22); L(3,13); p.ClosePath();
                    M(8,7); L(8,9); break;
                case 2: // truck
                    M(2,16); L(2,5); L(14,5); L(14,16); M(14,9); L(18,9); L(22,14); L(22,16); L(2,16);
                    M(6,18); L(6,20); M(18,18); L(18,20); break;
                case 3: // parcel
                    M(3,7); L(12,2); L(21,7); L(21,17); L(12,22); L(3,17); p.ClosePath();
                    M(3,7); L(12,12); L(21,7); M(12,12); L(12,22); break;
                case 4: // gamepad
                    M(5,6); L(19,6); L(22,18); L(19,19); L(15,15); L(9,15); L(5,19); L(2,18); p.ClosePath();
                    M(6,11); L(10,11); M(8,9); L(8,13); M(15,12); L(16,12); M(17,10); L(18,10); break;
                case 5: // pixel alien
                    M(2,16); L(2,10); L(6,10); L(6,6); L(18,6); L(18,10); L(22,10); L(22,16);
                    M(5,3); L(8,6); M(19,3); L(16,6); M(8,11); L(8,13); M(16,11); L(16,13);
                    M(6,20); L(6,17); L(18,17); L(18,20); break;
                case 6: // prism
                    M(2,20); L(12,3); L(22,20); p.ClosePath(); M(7,12); L(13,12); L(18,20); break;
                default: // pen nib
                    M(3,21); L(6,9); L(15,4); L(20,9); L(15,18); p.ClosePath();
                    M(3,21); L(12,12); M(17,2); L(22,7); break;
            }
            p.Stroke();
        }
    }

    public sealed partial class ProjectWUiController
    {
        private void AddClientMark(VisualElement parent, int id)
        {
            ClientAccount client = game.Client(id);
            if (client != null) parent.Add(new ClientMark(client.Mark));
        }

        private void AddClientBadge(VisualElement parent, int id)
        {
            ClientAccount client = game.Client(id);
            if (client == null) return;
            var row = Box("client-row");
            AddClientMark(row, id);
            row.Add(Text(client.Name + " · " + game.CompanyRules.Industries[client.Field].Name +
                (client.Active ? " · 기존 거래처" : client.Deliveries > 0 ? " · 이탈" : " · 신규"), "body"));
            parent.Add(row);
        }

        private void ShowClients()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("거래처 명부", "납품 실적과 거래 이력", out ScrollView scroll, out VisualElement footer);
            bool any = false;
            for (int id = 1; id <= (game.Company.Accounts?.Length ?? 0); id++)
            {
                ClientAccount client = game.Client(id);
                if (!client.Active && client.Deliveries == 0) continue;
                any = true;
                AddClientBadge(scroll, id);
                scroll.Add(Text("납품 " + client.Deliveries + "회 · 누적 " + MilestoneSimulation.Woon(client.Revenue), "body"));
                foreach (WorkGroup work in game.Groups)
                    if (work.ClientId == id)
                        scroll.Add(Text(work.Name + " · " + WorkStateLabel(work.State) + " · " +
                            MilestoneSimulation.Woon(work.RewardCredits), "muted"));
            }
            if (!any) scroll.Add(Text("첫 계약을 납품하면 거래처가 등록됩니다.", "body"));
            CompanyAction(footer, "닫기", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }
    }
}
