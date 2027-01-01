using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Data.Defs
{
    /// <summary>떠돌이 용병 (Rules/wanderers.json, R-212). 파일이 없으면 떠돌이 용병 없음.</summary>
    public sealed class WandererRules
    {
        public const string File = "wanderers.json";
        public static readonly WandererRules None = new WandererRules();

        /// <summary>하루에 오는 수.</summary>
        public int CountMin { get; private set; }
        public int CountMax { get; private set; }
        /// <summary>내 닉네임 장수 레벨에서 벗어나는 폭.</summary>
        public int LevelSpread { get; private set; }
        /// <summary>부대 인원 = 통솔 한도 × 이 사이.</summary>
        public Fix FillMin { get; private set; }
        public Fix FillMax { get; private set; }
        public Fix TrainingMin { get; private set; }
        public Fix TrainingMax { get; private set; }
        public IReadOnlyList<string> TroopTypes { get; private set; } = new List<string>();
        public IReadOnlyList<string> Names { get; private set; } = new List<string>();
        public bool Enabled => CountMax > 0;

        public static WandererRules From(JObject o, IReadOnlyDictionary<string, TroopTypeDef> troopTypes)
        {
            var r = new WandererRules
            {
                CountMin = (int)JsonUtil.RequireLong(o, "countMin", File),
                CountMax = (int)JsonUtil.RequireLong(o, "countMax", File),
                LevelSpread = (int)JsonUtil.RequireLong(o, "levelSpread", File),
                FillMin = JsonUtil.RequireFix(o, "fillMin", File),
                FillMax = JsonUtil.RequireFix(o, "fillMax", File),
                TrainingMin = JsonUtil.RequireFix(o, "trainingMin", File),
                TrainingMax = JsonUtil.RequireFix(o, "trainingMax", File),
                TroopTypes = JsonUtil.StringList(o, "troopTypes"),
                Names = JsonUtil.StringList(o, "names"),
            };
            if (r.CountMin < 0 || r.CountMax < r.CountMin) throw new DataException(File + ": 0 ≤ countMin ≤ countMax.");
            if (r.LevelSpread < 0) throw new DataException(File + ": levelSpread는 0 이상.");
            if (r.FillMin <= Fix.Zero || r.FillMax < r.FillMin || r.FillMax > Fix.OneValue) throw new DataException(File + ": 0 < fillMin ≤ fillMax ≤ 1.");
            if (r.TrainingMin < Fix.Zero || r.TrainingMax < r.TrainingMin || r.TrainingMax > Fix.OneValue) throw new DataException(File + ": 0 ≤ trainingMin ≤ trainingMax ≤ 1.");
            if (r.Enabled && (r.TroopTypes.Count == 0 || r.Names.Count == 0)) throw new DataException(File + ": troopTypes · names가 비었습니다.");
            foreach (var t in r.TroopTypes) if (!troopTypes.ContainsKey(t)) throw new DataException(File + ": 없는 병종 '" + t + "'.");
            return r;
        }
    }
}
