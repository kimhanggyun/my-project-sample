using System.Threading.Tasks;
using Game.Battle.Model.Crowd;
using Game.Flow;
using Game.Unity.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Unity.Screens
{
    /// <summary>
    /// 전투 이어하기 물음 (R-55): 지난번 전투가 중간에 끝났다. [이어하기]는 멈춘 곳부터(멈춘 채로 시작),
    /// [자동으로 끝내기]는 모든 아군 군단을 위임하고 끝까지 돌려 바로 결과 화면으로 (전투 화면 없이).
    /// 다시 돌리기는 다른 스레드에서 (2026-12-04 사용자 "이 상태에서 너무 오래 머문다 — 신속히 결과를 내라"):
    /// 누르면 바로 버튼이 진행 줄로 바뀌고 (지난 전투 맞추는 중 → 끝까지 n%), 화면은 멈추지 않는다. 데이터 읽기(준비)만 화면 스레드.
    /// </summary>
    public sealed class ResumeBattleScreen : GameScreen
    {
        private Task _job;
        private ResumedBattle _resumed;
        private System.Exception _error;
        private bool _auto;
        private volatile int _tick, _limit;
        private volatile bool _restored;
        private RectTransform _buttons, _working, _fill;
        private Text _status;
        private float _t;

        public override void Build()
        {
            Ui.Column(Root, 24, 48).childAlignment = TextAnchor.MiddleCenter;
            var s = Ctx.SuspendedBattle;
            Ui.Size(Ui.Label(Root, T("ui.resume.title"), Ui.FontTitle, TextAnchor.MiddleCenter), 140);
            string step = s?.StepId ?? "";
            try { if (s != null) step = T(Ctx.Flow.LoadStep(s.StepId).NameKey); } catch (System.Exception) { }
            Ui.Label(Root, T("ui.resume.body", step), Ui.FontSmall, TextAnchor.MiddleCenter);
            Ui.Label(Root, T("ui.resume.note"), 24, TextAnchor.MiddleCenter, Palette.TextDim);
            _buttons = Ui.Rect(Root, "Buttons");
            Ui.Column(_buttons, 24, 0);
            Ui.PrimaryButton(_buttons, T("ui.resume.autoFinish"), () => Open(true), 130, 34);
            Ui.SecondaryButton(_buttons, T("ui.resume.continue"), () => Open(false), 110, 30);
            // 진행 줄 (누른 뒤)
            _working = Ui.Rect(Root, "Working");
            Ui.Column(_working, 16, 0).childAlignment = TextAnchor.MiddleCenter;
            _status = Ui.Label(_working, "", 30, TextAnchor.MiddleCenter);
            _status.fontStyle = FontStyle.Bold;
            Ui.Size(_status, 50);
            var track = Ui.Rect(_working, "Track");
            Ui.Size(track, 22);
            var tb = Ui.Background(track, new Color(0f, 0f, 0f, 0.1f)); tb.sprite = UiShapes.Rounded(11); tb.type = Image.Type.Sliced;
            track.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            _fill = Ui.Rect(track, "Fill");
            _fill.anchorMin = Vector2.zero; _fill.anchorMax = new Vector2(0f, 1f); _fill.offsetMin = _fill.offsetMax = Vector2.zero;
            Ui.Background(_fill, Palette.Good).raycastTarget = false;
            _working.gameObject.SetActive(false);
        }

        public override bool OnBack() => _job != null; // 계산 중에는 뒤로 막음

        private void Open(bool autoFinish)
        {
            if (_job != null) return;
            ResumeWork work = null;
            try { work = BattleResume.Prepare(Ctx.Flow, Ctx.SuspendedBattle); } catch (System.Exception) { }
            if (work == null) { Ctx.ClearSuspendedBattle(); App.Show(new ResumeFailedScreen()); return; }
            _auto = autoFinish;
            _buttons.gameObject.SetActive(false);
            _working.gameObject.SetActive(true);
            _job = Task.Run(() =>
            {
                try
                {
                    var r = BattleResume.Run(work);
                    _restored = true;
                    if (r != null && autoFinish)
                    {
                        var b = r.Crowd;
                        _limit = (int)((b.FlagPos.HasValue ? b.Rules.FlagMaxSeconds : b.Rules.MaxSeconds).ToDisplayDouble() / b.Rules.TickSeconds.ToDisplayDouble());
                        foreach (var a in b.TeamArmies(CrowdBattle.Ally)) if (b.Standing(a) && !a.Delegated) b.SetDelegated(a.Id, true);
                        for (int i = 0; i < 40000 && !b.IsOver; i++) { b.Step(); _tick = (int)b.Tick; }
                    }
                    _resumed = r;
                }
                catch (System.Exception e) { _error = e; }
            });
        }

        public override void Tick(float deltaTime)
        {
            if (_job == null) return;
            _t += deltaTime;
            if (!_job.IsCompleted)
            {
                // 맞추는 중은 앞뒤로 흐르는 줄, 끝까지 가는 중은 n%
                if (!_restored || !_auto || _limit <= 0)
                {
                    _status.text = T("ui.resume.restoring");
                    float x = Mathf.PingPong(_t * 0.8f, 1f);
                    _fill.anchorMin = new Vector2(Mathf.Max(0f, x - 0.25f), 0f); _fill.anchorMax = new Vector2(Mathf.Min(1f, x + 0.25f), 1f);
                }
                else
                {
                    float p = Mathf.Clamp01((float)_tick / _limit);
                    _status.text = T("ui.resume.finishing", Mathf.RoundToInt(p * 100f));
                    _fill.anchorMin = Vector2.zero; _fill.anchorMax = new Vector2(p, 1f);
                }
                return;
            }
            var job = _job;
            _job = null;
            if (_error != null) Debug.LogWarning("이어하기 계산 실패: " + _error.Message);
            if (_resumed == null) { Ctx.ClearSuspendedBattle(); App.Show(new ResumeFailedScreen()); return; }
            if (_auto) CrowdSortie.Complete(App, _resumed.Plan, _resumed.MapId, _resumed.Crowd, Game.Online.FlagActions.Take);
            else App.Show(CrowdSortie.Resume(App, _resumed, false));
        }
    }

    /// <summary>이어 할 수 없을 때 (데이터가 바뀌었거나 기록이 깨짐). 가져간 군량은 돌려받지 못한다.</summary>
    public sealed class ResumeFailedScreen : GameScreen
    {
        public override void Build()
        {
            Ui.Column(Root, 24, 48).childAlignment = TextAnchor.MiddleCenter;
            Ui.Size(Ui.Label(Root, T("ui.resume.failed"), Ui.FontSmall, TextAnchor.MiddleCenter), 300);
            Ui.Button(Root, T("ui.common.ok"), () => App.ShowMain(), 140);
        }
    }
}
