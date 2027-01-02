using System.Collections.Generic;
using Game.Data.Json;
using Game.Foundation.Math;
using Newtonsoft.Json.Linq;

namespace Game.Territory
{
    /// <summary>떠돌이 부대의 진형 하나와 그 진형으로 서는 병종.</summary>
    public sealed class BandFormation
    {
        public string Id { get; internal set; }
        public string TroopType { get; internal set; }
    }

    /// <summary>떠돌이 부대 세기 단계 (좋은 진형일수록 강한 적).</summary>
    public sealed class BandTier
    {
        public string Id { get; internal set; }
        public int Weight { get; internal set; }
        public int Corps { get; internal set; }
        public long Troops { get; internal set; }
        public long Exp { get; internal set; }
        public IReadOnlyList<string> Generals { get; internal set; }
        public IReadOnlyList<BandFormation> Formations { get; internal set; }
    }

    /// <summary>떠돌이 부대 데이터 (data/Territory/bands.json, territory-v2.md 2.7, verification R-218). 파일이 없으면 떠돌이 부대 없음.</summary>
    public sealed class BandDefs
    {
        public const string File = "Territory/bands.json";

        /// <summary>구역 크기 (백만분의 1도, areaKm을 flags.json의 1도당 미터로 바꾼 것).</summary>
        public long AreaLatE6 { get; private set; }
        public long AreaLonE6 { get; private set; }
        public int StayDays { get; private set; }
        public Fix Chance { get; private set; }
        public long RadiusM { get; private set; }
        public IReadOnlyList<string> Maps { get; private set; }
        public IReadOnlyList<BandTier> Tiers { get; private set; }
        public int TotalWeight { get; private set; }

        public static BandDefs Load(IDataSource source, FlagDefs flags)
        {
            var o = JsonUtil.ParseObject(source.ReadText(File));
            long km = JsonUtil.RequireLong(o, "areaKm", File);
            var d = new BandDefs
            {
                AreaLatE6 = km * 1000 * Game.Foundation.Geo.GeoPoint.Scale / flags.MetersPerDegreeLat,
                AreaLonE6 = km * 1000 * Game.Foundation.Geo.GeoPoint.Scale / flags.MetersPerDegreeLon,
                StayDays = (int)JsonUtil.RequireLong(o, "stayDays", File),
                Chance = JsonUtil.RequireFix(o, "chance", File),
                RadiusM = JsonUtil.RequireLong(o, "radiusM", File),
                Maps = JsonUtil.StringList(o, "maps"),
            };
            if (km < 2 || km > 500 || d.StayDays < 1 || d.Chance < Fix.Zero || d.Chance > Fix.FromInt(1) || d.RadiusM < 1) throw new DataException($"{File}: 구역 크기 · 머무는 날 · 확률 · 반지름이 잘못되었습니다.");
            if (d.Maps.Count == 0) throw new DataException($"{File}.maps: 하나 이상이어야 합니다.");
            foreach (var m in d.Maps) if (!flags.IsMap(m)) throw new DataException($"{File}.maps: '{m}'은 {FlagDefs.File}의 maps에 없습니다.");
            var tiers = new List<BandTier>();
            foreach (var t in o["tiers"] as JArray ?? new JArray())
            {
                var to = (JObject)t;
                string at = File + ".tiers." + JsonUtil.RequireString(to, "id", File + ".tiers");
                var forms = new List<BandFormation>();
                foreach (var f in to["formations"] as JArray ?? new JArray())
                    forms.Add(new BandFormation { Id = JsonUtil.RequireString((JObject)f, "id", at), TroopType = JsonUtil.RequireString((JObject)f, "troopType", at) });
                var tier = new BandTier
                {
                    Id = (string)to["id"],
                    Weight = (int)JsonUtil.RequireLong(to, "weight", at),
                    Corps = (int)JsonUtil.RequireLong(to, "corps", at),
                    Troops = JsonUtil.RequireLong(to, "troops", at),
                    Exp = JsonUtil.RequireLong(to, "exp", at),
                    Generals = JsonUtil.StringList(to, "generals"),
                    Formations = forms,
                };
                if (tier.Weight < 1 || tier.Corps < 1 || tier.Corps > 9 || tier.Troops < 1 || tier.Exp < 0) throw new DataException($"{at}: 무게 · 부대 수(1 ~ 9) · 병력 · 경험치가 잘못되었습니다.");
                if (tier.Generals.Count < tier.Corps) throw new DataException($"{at}.generals: 부대 수만큼 있어야 합니다.");
                if (forms.Count == 0) throw new DataException($"{at}.formations: 하나 이상이어야 합니다.");
                d.TotalWeight += tier.Weight;
                tiers.Add(tier);
            }
            if (tiers.Count == 0) throw new DataException($"{File}.tiers: 하나 이상이어야 합니다.");
            d.Tiers = tiers;
            return d;
        }
    }
}
