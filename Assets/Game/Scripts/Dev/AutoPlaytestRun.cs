#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PotionGiant.Dev
{
    /// <summary>
    /// Dev only. AutoPlaytest step 5: a natural run nobody interferes with. The player starts on a lookout tower and,
    /// like a player who follows the HUD's refuge guide, moves to the nearest valid refuge when a potion is raised. The
    /// first cash-out offer is left to expire, the second one is taken. Then the end screen, "Run again", and a forced
    /// death with its own end screen.
    /// </summary>
    public partial class AutoPlaytest
    {
        const int MaxRunAttempts = 3;
        const int WavesBeforeBanking = 2;
        const float RunAttemptSeconds = 45f;        // unscaled; two waves take about 20 s at x6

        /// <summary>Order in which one natural potion's events arrived (0 = never).</summary>
        sealed class RunThrow
        {
            public PotionThrow t;
            public int tell, launch, land, started, ended, survived;
        }

        // ---- switched on only while the natural run is recorded ----
        bool logRun;
        readonly List<RunThrow> runThrows = new List<RunThrow>(16);
        readonly List<string> runLog = new List<string>(128);
        float runLogStart;
        int runDiedSeq;

        // ---- per attempt ----
        PotionThrow moveFor;                        // a bottle was raised: go to the refuge for it
        bool offerOpen;
        bool runEnded;
        RunSummary runSummary;
        RunPhase runEndedPhase;
        int wavesStartedInRun, wavesSurvivedInRun;
        bool waveOrderBroken;

        // ---- over all attempts ----
        int wavesSurvivedTotal, potionsSurvivedTotal, coinAwards, coinsAwarded;
        int offers, offersExpired, offersBanked, offersOutsideCalm, offersWithWrongAmount;
        bool bankGuardChecked;

        // ====================================================================================================
        //  events only this step looks at
        // ====================================================================================================

        RunThrow RunRecord(PotionThrow t)
        {
            for (int i = runThrows.Count - 1; i >= 0; i--)
                if (ReferenceEquals(runThrows[i].t, t)) return runThrows[i];
            var record = new RunThrow { t = t };
            runThrows.Add(record);
            return record;
        }

        void RunLog(string text)
        {
            if (runLog.Count < 160) runLog.Add(F(Time.realtimeSinceStartup - runLogStart) + " " + text);
        }

        void RunTell(PotionThrow t)
        {
            RunRecord(t).tell = seq;
            moveFor = t;
            RunLog("PotionTell " + t.type + " at " + t.region);
        }

        void OnWaveStarted(int wave)
        {
            seq++;
            if (!logRun) return;
            wavesStartedInRun++;
            if (wave != wavesStartedInRun) waveOrderBroken = true;
            RunLog("WaveStarted " + wave);
        }

        void OnWaveSurvived(int wave)
        {
            seq++;
            if (!logRun) return;
            wavesSurvivedInRun++;
            wavesSurvivedTotal++;
            if (wave != wavesSurvivedInRun) waveOrderBroken = true;
            RunLog("WaveSurvived " + wave);
        }

        void OnPotionSurvived(PotionThrow t)
        {
            try
            {
                seq++;
                if (!logRun || t == null) return;
                potionsSurvivedTotal++;
                RunRecord(t).survived = seq;
                RunLog("PotionSurvived " + t.type);
            }
            catch (Exception e) { HandlerFault("PotionSurvived", e); }
        }

        void OnCoinsAwarded(int amount)
        {
            seq++;
            if (!logRun) return;
            coinAwards++;
            coinsAwarded += amount;
            RunLog("CoinsAwarded " + amount);
        }

        void OnCashOutOffered(int coins, float seconds)
        {
            try
            {
                seq++;
                offerOpen = true;
                if (!logRun) return;
                offers++;
                if (G.Flow.Phase != RunPhase.Calm) offersOutsideCalm++;
                if (coins != G.Progress.UnbankedCoins || coins <= 0) offersWithWrongAmount++;
                RunLog("CashOutOffered " + coins + " for " + F(seconds) + " s");
            }
            catch (Exception e) { HandlerFault("CashOutOffered", e); }
        }

        void OnCashOutClosed(bool banked)
        {
            seq++;
            offerOpen = false;
            if (!logRun) return;
            if (banked) offersBanked++; else offersExpired++;
            RunLog("CashOutClosed " + (banked ? "banked" : "not banked"));
        }

        void OnRunEnded(RunSummary summary)
        {
            seq++;
            runEnded = true;
            runSummary = summary;
            runEndedPhase = G.Flow.Phase;
            if (logRun) RunLog("RunEnded");
        }

        // ====================================================================================================
        //  5. the run loop
        // ====================================================================================================

        IEnumerator StepRunLoop()
        {
            if (!CanDrive("the natural run") || OverBudget(BudgetRun, "the natural run")) yield break;
            policing = false;
            lockClear = false;
            expecting = false;
            myThrow = null;
            myDisaster = null;
            SetTimeScale(RunTimeScale);
            runLogStart = Time.realtimeSinceStartup;

            for (int attempt = 1; attempt <= MaxRunAttempts; attempt++)
            {
                moveFor = null;
                offerOpen = false;
                runEnded = false;
                runSummary = null;
                wavesStartedInRun = 0;
                wavesSurvivedInRun = 0;
                runDiedSeq = 0;
                logRun = true;
                yield return Restart(true, attempt == 1 ? "the weather tests" : "the death in natural run " + (attempt - 1));
                yield return PlayNaturalRun();
                logRun = false;
                if (!runEnded || !winDied) break;                           // banked, or nothing ended it
                if (attempt == MaxRunAttempts || Elapsed + 30f > BudgetRun) break;
                PlaytestReport.Info("run: natural run " + attempt + " ended in wave " + wavesStartedInRun + ", killed by " + winKilledBy +
                    "; trying again to reach the cash-out");
                yield return EndScreen("the natural run's death", "", true);
                SetTimeScale(RunTimeScale);
            }

            PlaytestReport.Info("run: event log: " + string.Join(" > ", runLog.ToArray()));
            ReportRunEvents();

            if (runEnded)
            {
                CheckSummary("run", runSummary, winDied);
                yield return EndScreen(winDied ? "the natural run's death" : "banking", "end screen", false);
            }

            yield return ForcedDeath();
        }

        /// <summary>One natural run from Countdown until it is banked, lost, or out of time.</summary>
        IEnumerator PlayNaturalRun()
        {
            Refuge tower = FindRefuge(RefugeKind.Lookout, Region.Village);
            if (tower != null) yield return Park(tower.standPoint, YawTowards(tower.standPoint, Vector3.zero));
            RefugeKind standingOn = RefugeKind.Lookout;
            BeginWindow();

            float real = 0f;
            while (!runEnded && real < RunAttemptSeconds)
            {
                if (!bankGuardChecked && G.Flow.Phase == RunPhase.Wave)
                {
                    bankGuardChecked = true;
                    G.Flow.BankAndLeave();
                    PlaytestReport.Check(G.Flow.Phase == RunPhase.Wave && !runEnded, "run: BankAndLeave does nothing while no offer is up (phase " + G.Flow.Phase + ")");
                }

                if (moveFor != null)
                {
                    PotionThrow t = moveFor;
                    moveFor = null;
                    if (tower == null || !Refuge.Protects(standingOn, t.type))
                    {
                        Refuge safe = Refuge.Nearest(G.Player.Position, t.type);
                        if (safe != null)
                        {
                            standingOn = safe.kind;
                            yield return Park(safe.standPoint, YawTowards(safe.standPoint, t.target));
                        }
                    }
                }

                if (offerOpen && G.Flow.Phase == RunPhase.Calm && wavesSurvivedInRun >= WavesBeforeBanking)
                {
                    yield return BankTheOffer();
                    if (runEnded) break;
                }

                yield return null;
                real += RealDt;
            }
            if (runEnded) yield break;

            PlaytestReport.Fail("run: after " + F(real) + " s at x" + F(RunTimeScale) + " the natural run was neither banked nor lost (phase " + G.Flow.Phase +
                ", wave " + G.Flow.Wave + ", " + wavesSurvivedInRun + " waves survived); ending it with G.Player.Kill");
            G.Player.Kill(new DamageInfo(100f, DamageKind.Other));
            yield return WaitFor(() => runEnded, 2f);
            if (!waitOk) PlaytestReport.Fail("run: GameEvents.RunEnded was not raised within 2 s of the player's death");
        }

        IEnumerator BankTheOffer()
        {
            SetTimeScale(1f);                       // real time, so the prompt is still up after the screenshot
            yield return Frames(3);
            PlaytestReport.Info("run: buttons while the cash-out prompt is up: " + ButtonList());
            yield return Shot("cash out");
            if (offerOpen && G.Flow.Phase == RunPhase.Calm)
            {
                int pot = G.Progress.UnbankedCoins, before = G.Progress.Coins;
                G.Flow.BankAndLeave();
                yield return WaitFor(() => runEnded, 2f);
                PlaytestReport.Check(waitOk && runEndedPhase == RunPhase.Banked, "run: BankAndLeave during the offer ends the run (" +
                    (waitOk ? "phase " + runEndedPhase : "no RunEnded within 2 s, phase " + G.Flow.Phase) + ")");
                if (waitOk)
                    PlaytestReport.Check(G.Progress.Coins - before == pot && pot > 0, "run: banking adds the pot to the profile (" + before + " + " + pot + " -> " + G.Progress.Coins + " coins)");
                if (waitOk && SaveSystem.FilePath == PlaytestReport.SavePath)
                    PlaytestReport.Check(File.Exists(PlaytestReport.SavePath), "run: the profile is written to disk after banking");
            }
            else
            {
                PlaytestReport.Warn("run: the cash-out offer closed before the harness could take it (phase " + G.Flow.Phase + ")");
            }
            if (!runEnded) SetTimeScale(RunTimeScale);
        }

        // ---------------------------------------------- what the events showed ----------------------------------------------

        void ReportRunEvents()
        {
            var problems = new StringBuilder();
            int complete = 0, landed = 0;
            for (int i = 0; i < runThrows.Count; i++)
            {
                RunThrow r = runThrows[i];
                string problem = OrderProblem(r);
                if (problem.Length == 0 && runDiedSeq > 0 && r.survived > runDiedSeq) problem = "reported as survived after the player had died";
                if (problem.Length > 0) problems.Append(" [").Append(r.t.type).Append(" #").Append(r.t.id).Append(": ").Append(problem).Append(']');
                if (r.land > 0) landed++;
                if (r.survived > 0) complete++;
            }
            PlaytestReport.Check(landed > 0 && problems.Length == 0, "run: PotionTell > PotionLaunched > DisasterStarted / PotionLanded > DisasterEnded > PotionSurvived arrive in order (" +
                runThrows.Count + " potions, " + landed + " landed, " + complete + " survived)" + problems);

            PlaytestReport.Check(wavesStartedInRun > 0 && !waveOrderBroken, "run: WaveStarted and WaveSurvived count up from 1 without gaps");
            PlaytestReport.Check(wavesSurvivedTotal > 0, "run: WaveSurvived is raised (" + wavesSurvivedTotal + " waves survived by moving to the advised refuge)");
            if (potionsSurvivedTotal > 0)
                PlaytestReport.Check(coinAwards > 0 && coinsAwarded > 0, "run: surviving potions pays coins (" + potionsSurvivedTotal + " survived, " + coinAwards + " awards, " + coinsAwarded + " coins)");
            else
                PlaytestReport.Warn("run: no potion was survived, so the coin award was not tested");

            if (wavesSurvivedTotal > 0)
            {
                PlaytestReport.Check(offers > 0, "run: CashOutOffered is raised after a survived wave (" + offers + " offers)");
                if (offers > 0)
                {
                    PlaytestReport.Check(offersOutsideCalm == 0, "run: the offer comes in the Calm phase" + (offersOutsideCalm > 0 ? " - " + offersOutsideCalm + " did not" : ""));
                    PlaytestReport.Check(offersWithWrongAmount == 0, "run: the offer is for the unbanked coins" + (offersWithWrongAmount > 0 ? " - " + offersWithWrongAmount + " were not" : ""));
                }
                if (offers > offersBanked)
                    PlaytestReport.Check(offersExpired > 0, "run: an offer nobody takes closes by itself and the run goes on (" + offersExpired + " expired)");
            }
            else
            {
                PlaytestReport.Warn("run: no wave was survived, so the cash-out offer was not tested");
            }
        }

        static string OrderProblem(RunThrow r)
        {
            if (r.tell == 0) return "no PotionTell";
            if (r.launch > 0 && r.launch < r.tell) return "launched before the tell";
            if (r.land > 0 && r.launch == 0) return "landed without PotionLaunched";
            if (r.land > 0 && r.land < r.launch) return "landed before it was launched";
            if (r.land > 0 && r.started == 0) return "landed but no disaster started";
            if (r.ended > 0 && r.ended < r.started) return "ended before it started";
            if (r.survived > 0 && r.land == 0) return "survived without landing";
            if (r.survived > 0 && r.ended == 0) return "survived but its disaster never ended";
            if (r.survived > 0 && r.survived < r.ended) return "survived before its disaster ended";
            return "";
        }

        static void CheckSummary(string label, RunSummary s, bool died)
        {
            if (s == null) { PlaytestReport.Fail(label + ": RunEnded came without a RunSummary"); return; }
            var sb = new StringBuilder();
            if (s.died != died) sb.Append("died is ").Append(s.died).Append("; ");
            if (s.banked == died) sb.Append("banked is ").Append(s.banked).Append("; ");
            if (s.coinsKept + s.coinsLost != s.coinsEarned) sb.Append("coins kept ").Append(s.coinsKept).Append(" + lost ").Append(s.coinsLost).Append(" is not the ").Append(s.coinsEarned).Append(" earned; ");
            if (!died && s.coinsLost != 0) sb.Append("banking lost ").Append(s.coinsLost).Append(" coins; ");
            if (s.secondsSurvived <= 0f) sb.Append("secondsSurvived is 0; ");
            if (s.potionsSurvived > 0 && s.xpGained <= 0) sb.Append("no XP for ").Append(s.potionsSurvived).Append(" survived potions; ");
            if (s.levelAfter < s.levelBefore || s.levelAfter < 1) sb.Append("level ").Append(s.levelBefore).Append(" -> ").Append(s.levelAfter).Append("; ");
            if (s.bestWave < s.waveReached) sb.Append("bestWave ").Append(s.bestWave).Append(" is below the wave reached; ");
            if (died && !s.hasKiller) sb.Append("no killer; ");
            if (died && string.IsNullOrEmpty(s.killerText)) sb.Append("killerText is empty; ");
            if (died && string.IsNullOrEmpty(s.tip)) sb.Append("tip is empty; ");
            PlaytestReport.Check(sb.Length == 0, label + ": the RunSummary is filled in (" + (s.died ? "died" : s.banked ? "banked" : "neither died nor banked") + ", wave " +
                s.waveReached + ", " + s.potionsSurvived + " potions, " + F(s.secondsSurvived) + " s, coins " + s.coinsEarned + " earned / " + s.coinsKept + " kept / " + s.coinsLost +
                " lost, +" + s.xpGained + " XP, level " + s.levelBefore + " -> " + s.levelAfter + (s.hasKiller ? ", \"" + s.killerText + "\"" : "") + ")" +
                (sb.Length == 0 ? "" : " - " + sb));
        }

        // ---------------------------------------------- end screens ----------------------------------------------

        /// <summary>The end screen must offer a usable "Run again" that starts a clean countdown within 2 s.</summary>
        IEnumerator EndScreen(string after, string shotName, bool quiet)
        {
            SetTimeScale(1f);
            Button again = null;
            yield return WaitFor(() =>
            {
                again = FindButton("run again", "play again", "again");
                return again != null && again.gameObject.activeInHierarchy && again.IsInteractable();
            }, 4f);
            bool usable = waitOk;
            string state = again == null ? "no such button exists" : !again.gameObject.activeInHierarchy ? "the button is hidden" :
                again.IsInteractable() ? "usable after " + F(waitTook) + " s" : "the button is not interactable";
            if (!quiet || !usable)
                PlaytestReport.Check(usable, "end screen after " + after + ": \"Run again\" is there (" + state + ")");

            if (shotName.Length > 0)
            {
                yield return WaitReal(1.2f);        // let the panel finish its entrance
                PlaytestReport.Info("end screen after " + after + ": visible buttons: " + ButtonList());
                yield return Shot(shotName);
                if (usable && EventSystem.current != null && EventSystem.current.currentSelectedGameObject != again.gameObject)
                    PlaytestReport.Warn("end screen after " + after + ": \"Run again\" is not focused by default (selected: " +
                        (EventSystem.current.currentSelectedGameObject != null ? EventSystem.current.currentSelectedGameObject.name : "nothing") + ")");
            }

            if (!usable) { G.Flow.RestartRun(); yield break; }
            if (shotName.Length == 0) yield return WaitReal(0.8f);      // an end screen may ignore input for a moment after it appears
            again.onClick.Invoke();
            yield return WaitFor(() => G.Flow.Phase == RunPhase.Countdown && G.Player.IsAlive, 2f);
            if (!quiet || !waitOk)
                PlaytestReport.Check(waitOk, "end screen after " + after + ": \"Run again\" is back in Countdown " + (waitOk ? "after " + F2(waitTook) + " s" : "- NOT within 2 s, phase " + G.Flow.Phase));
            if (!waitOk) { G.Flow.RestartRun(); yield break; }
            if (quiet) yield break;

            yield return WaitReal(0.5f);
            var sb = new StringBuilder(HazardProblems(true));
            if (G.Player.Health < G.Player.MaxHealth - 0.5f) sb.Append("health ").Append(F(G.Player.Health)).Append("; ");
            if (UiState.ModalOpen) sb.Append("a modal screen is still open; ");
            if (again != null && again.gameObject.activeInHierarchy) sb.Append("the end screen is still showing; ");
            PlaytestReport.Check(sb.Length == 0, "end screen after " + after + ": the new run starts clean" + (sb.Length == 0 ? "" : " - " + sb));
        }

        /// <summary>Kills the player in the countdown: the other way a run can end, whatever the natural run did.</summary>
        IEnumerator ForcedDeath()
        {
            SetTimeScale(1f);
            yield return EnsureRunning();
            yield return WaitReal(0.3f);
            runEnded = false;
            runSummary = null;
            BeginWindow();
            G.Player.Kill(new DamageInfo(100f, DamageKind.PotionPool));
            yield return WaitFor(() => runEnded, 2f);
            PlaytestReport.Check(waitOk && winDied && !G.Player.IsAlive && G.Flow.Phase == RunPhase.Dead, "death: G.Player.Kill raises PlayerDied and RunEnded (RunEnded " + waitOk +
                ", PlayerDied " + winDied + ", alive " + G.Player.IsAlive + ", phase " + G.Flow.Phase + ")");
            if (waitOk) CheckSummary("death", runSummary, true);
            yield return EndScreen("a death", "death screen", false);
        }
    }
}
#endif
