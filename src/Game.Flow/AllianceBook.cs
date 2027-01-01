using System;
using System.Collections.Generic;
using Game.Online;
using Game.Territory;

namespace Game.Flow
{
    /// <summary>
    /// 연합 장부 (territory.md 6장, verification R-49): 만들기·가입·탈퇴. 저장소와 무관한 계산 (참고 서버·가짜 서버 공통).
    /// 한 계정은 한 연합에만, 인원 상한까지. 이름은 앞뒤 공백을 빼고 길이 범위 안, 다른 연합과 같으면 안 된다(대소문자 무시).
    /// 연합장이 나가면 다음 사람이 연합장, 마지막 사람이 나가면 연합이 없어진다.
    /// 연합장 넘기기 · 공지 · 연합원 소식 (R-214): 새로 연합장이 된 사람에게 우편.
    /// 가입 방식 (R-50): 열림이면 바로 가입, 닫힘이면 신청 → 연합장이 수락·거절. 연합장은 내보낼 수 있다. 어딘가 들어가면 다른 곳의 신청은 지운다.
    /// </summary>
    public static class AllianceBook
    {
        /// <summary>공지 길이 상한 (글자).</summary>
        public const int NoticeMax = 40;

        public static Alliance Of(Dictionary<string, Alliance> alliances, string accountId)
        {
            if (accountId == null) return null;
            foreach (var a in alliances.Values) if (a.Members.Contains(accountId)) return a;
            return null;
        }

        public static AllianceResponse Create(TerritoryDefs defs, Dictionary<string, Alliance> alliances, string accountId, string name, string newId, long now)
        {
            if (Of(alliances, accountId) != null) return Fail(AllianceReasons.AlreadyMember, alliances, accountId);
            string n = (name ?? "").Trim();
            if (n.Length < defs.AllianceNameMin || n.Length > defs.AllianceNameMax) return Fail(AllianceReasons.BadName, alliances, accountId);
            foreach (var a in alliances.Values)
                if (string.Equals(a.Name, n, StringComparison.OrdinalIgnoreCase)) return Fail(AllianceReasons.NameTaken, alliances, accountId);
            var made = new Alliance { Id = newId, Name = n, LeaderAccountId = accountId, Members = { accountId }, CreatedAtUnixSeconds = now };
            alliances[newId] = made;
            DropRequests(alliances, accountId);
            return new AllianceResponse { Ok = true, Reason = AllianceReasons.Ok, Alliance = Copy(made) };
        }

        public static AllianceResponse Join(TerritoryDefs defs, Dictionary<string, Alliance> alliances, string accountId, string allianceId)
        {
            if (Of(alliances, accountId) != null) return Fail(AllianceReasons.AlreadyMember, alliances, accountId);
            if (allianceId == null || !alliances.TryGetValue(allianceId, out var a)) return Fail(AllianceReasons.NotFound, alliances, accountId);
            if (a.Members.Count >= defs.AllianceMemberMax) return Fail(AllianceReasons.Full, alliances, accountId);
            if (!a.Open)
            {
                if (!a.Requests.Contains(accountId)) a.Requests.Add(accountId);
                return new AllianceResponse { Ok = true, Reason = AllianceReasons.Requested };
            }
            a.Members.Add(accountId);
            DropRequests(alliances, accountId);
            return new AllianceResponse { Ok = true, Reason = AllianceReasons.Ok, Alliance = Copy(a) };
        }

        /// <summary>연합장의 관리 (R-50): 열기·닫기, 신청 수락(인원 상한·이미 다른 연합이면 안 됨)·거절, 내보내기(자기 자신은 안 됨).</summary>
        /// <param name="sendMail">받는 계정 · 우편 (연합장 넘기기). null = 안 보냄.</param>
        public static AllianceResponse Manage(TerritoryDefs defs, Dictionary<string, Alliance> alliances, string leaderId, AllianceManageRequest req, long now = 0, Action<string, Mail> sendMail = null)
        {
            var a = Of(alliances, leaderId);
            if (a == null) return Fail(AllianceReasons.NotMember, alliances, leaderId);
            if (a.LeaderAccountId != leaderId) return Fail(AllianceReasons.NotLeader, alliances, leaderId);
            string who = req?.AccountId;
            switch (req?.Action)
            {
                case AllianceActions.Open: a.Open = true; break;
                case AllianceActions.Close: a.Open = false; break;
                case AllianceActions.Accept:
                    if (who == null || !a.Requests.Contains(who)) return Fail(AllianceReasons.BadRequest, alliances, leaderId);
                    if (Of(alliances, who) != null) { a.Requests.Remove(who); return Fail(AllianceReasons.AlreadyMember, alliances, leaderId); }
                    if (a.Members.Count >= defs.AllianceMemberMax) return Fail(AllianceReasons.Full, alliances, leaderId);
                    a.Members.Add(who);
                    DropRequests(alliances, who);
                    break;
                case AllianceActions.Reject:
                    if (who == null || !a.Requests.Remove(who)) return Fail(AllianceReasons.BadRequest, alliances, leaderId);
                    break;
                case AllianceActions.Kick:
                    if (who == null || who == leaderId || !a.Members.Remove(who)) return Fail(AllianceReasons.BadRequest, alliances, leaderId);
                    break;
                case AllianceActions.Transfer:
                    if (who == null || who == leaderId || !a.Members.Contains(who)) return Fail(AllianceReasons.BadRequest, alliances, leaderId);
                    MakeLeader(a, who, now, sendMail);
                    break;
                case AllianceActions.Notice: a.Notice = CleanNotice(req.Text); break;
                default: return Fail(AllianceReasons.BadRequest, alliances, leaderId);
            }
            return new AllianceResponse { Ok = true, Reason = AllianceReasons.Ok, Alliance = Copy(a) };
        }

        private static void DropRequests(Dictionary<string, Alliance> alliances, string accountId)
        {
            foreach (var a in alliances.Values) a.Requests.Remove(accountId);
        }

        private static void MakeLeader(Alliance a, string who, long now, Action<string, Mail> sendMail)
        {
            a.LeaderAccountId = who;
            sendMail?.Invoke(who, new Mail { Kind = MailKinds.AllianceLeader, Note = a.Name, CreatedAtUnixSeconds = now });
        }

        /// <summary>공지 다듬기: 줄바꿈 · 꺾쇠(글자 꾸밈 표시)를 빼고 앞뒤 공백 없이 <see cref="NoticeMax"/>자까지. 비면 null.</summary>
        public static string CleanNotice(string text)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (text ?? "").Trim()) if (!char.IsControl(c) && c != '<' && c != '>') sb.Append(c);
            string s = sb.ToString().Trim();
            if (s.Length > NoticeMax) s = s.Substring(0, char.IsHighSurrogate(s[NoticeMax - 1]) ? NoticeMax - 1 : NoticeMax);
            return s.Length == 0 ? null : s;
        }

        public static AllianceResponse Leave(Dictionary<string, Alliance> alliances, string accountId, long now = 0, Action<string, Mail> sendMail = null)
        {
            var a = Of(alliances, accountId);
            if (a == null) return Fail(AllianceReasons.NotMember, alliances, accountId);
            a.Members.Remove(accountId);
            if (a.Members.Count == 0) alliances.Remove(a.Id);
            else if (a.LeaderAccountId == accountId) MakeLeader(a, a.Members[0], now, sendMail);
            return new AllianceResponse { Ok = true, Reason = AllianceReasons.Ok };
        }

        /// <summary>
        /// 영구 삭제된 계정을 연합에서 뺀다 (R-102, 2026-12-06 검토 7-17): 구성원에서 빼고 (대표였으면 다음 사람이 대표, 혼자였으면 연합이 사라짐) 가입 신청도 지운다.
        /// 바뀐 것이 있으면 true.
        /// </summary>
        public static bool Purge(Dictionary<string, Alliance> alliances, string accountId)
        {
            if (alliances == null || accountId == null) return false;
            bool changed = Leave(alliances, accountId).Ok;
            foreach (var a in alliances.Values) changed |= a.Requests != null && a.Requests.Remove(accountId);
            return changed;
        }

        /// <param name="infoOf">연합원 계정들 → 소식 (R-214, 내 연합만). null = 안 붙임.</param>
        public static AllianceListResponse List(TerritoryDefs defs, Dictionary<string, Alliance> alliances, string accountId, Func<IReadOnlyList<string>, List<AllianceMemberInfo>> infoOf = null)
        {
            var mine = Of(alliances, accountId);
            var r = new AllianceListResponse { MineId = mine?.Id, MemberMax = defs.AllianceMemberMax };
            if (mine != null && infoOf != null) r.Members = infoOf(mine.Members);
            foreach (var a in alliances.Values)
            {
                var c = Copy(a);
                if (a != mine) c.Notice = null; // 공지는 연합원만
                r.Alliances.Add(c);
            }
            r.Alliances.Sort((x, y) => string.CompareOrdinal(x.Name, y.Name));
            return r;
        }

        private static AllianceResponse Fail(string reason, Dictionary<string, Alliance> alliances, string accountId)
        {
            var mine = Of(alliances, accountId);
            return new AllianceResponse { Ok = false, Reason = reason, Alliance = mine == null ? null : Copy(mine) };
        }

        private static Alliance Copy(Alliance a) => new Alliance
        {
            Id = a.Id, Name = a.Name, LeaderAccountId = a.LeaderAccountId, Members = new List<string>(a.Members), CreatedAtUnixSeconds = a.CreatedAtUnixSeconds,
            Open = a.Open, Requests = new List<string>(a.Requests ?? new List<string>()), Notice = a.Notice,
        };
    }
}
