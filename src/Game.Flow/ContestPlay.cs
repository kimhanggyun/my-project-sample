using System.Collections.Generic;
using Game.Battle.Model.Contests;
using Game.Data.Defs;

namespace Game.Flow
{
    /// <summary>대결 화면이 쓰는 한 판 (연습 대결). A = 플레이어 쪽.</summary>
    public interface IContestPlay
    {
        ContestDef Def { get; }
        string GeneralA { get; }
        string GeneralB { get; }
        /// <summary>시간 안에 못 골랐을 때 무작위의 시드.</summary>
        ulong Seed { get; }
        IReadOnlyList<string> Choices { get; }
        bool IsOver { get; }
        ContestResult Result { get; }
        List<ContestRound> Rounds();
        List<string> Available();
        bool Choose(string actionId);
        string ChooseRandom(ulong seed);
        void AutoFinish();
    }
}
