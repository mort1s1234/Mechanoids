using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ApexMechanoids
{
    public class JobDriver_ApexRepairMech : JobDriver
    {
        private const int BaseTicksPerHeal = 120;

        private int ticksToNextRepair;

        private Pawn Mech => job != null ? job.GetTarget(TargetIndex.A).Thing as Pawn : null;

        private int TicksPerHeal => Mathf.RoundToInt(1f / pawn.GetStatValue(StatDefOf.MechRepairSpeed) * BaseTicksPerHeal);

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return Mech != null && pawn.Reserve(Mech, job, 1, -1, null, errorOnFailed);
        }

        public override IEnumerable<Toil> MakeNewToils()
        {
            if (!ModLister.CheckBiotech("Mech repair"))
            {
                yield break;
            }

            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnForbidden(TargetIndex.A);
            this.FailOn(() => Mech != null && Mech.IsAttacking());
            this.FailOn(() => TinkerRepairUtility.IsTinker(pawn) && !TinkerRepairUtility.HasRepairControl(pawn));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil repair = Toils_General.WaitWith(TargetIndex.A, int.MaxValue, useProgressBar: false, maintainPosture: true, maintainSleep: true);
            repair.WithEffect(EffecterDefOf.MechRepairing, TargetIndex.A);
            repair.PlaySustainerOrSound(SoundDefOf.RepairMech_Touch);
            repair.AddPreInitAction(delegate
            {
                ticksToNextRepair = TicksPerHeal;
            });
            repair.handlingFacing = true;
            repair.tickIntervalAction = delegate (int delta)
            {
                // Interval ticks skip the end/fail condition check (that runs in DriverTick), so
                // the target can already be gone here even though the job would fail next tick.
                Pawn mech = Mech;
                if (mech == null || mech.Destroyed)
                {
                    return;
                }

                ticksToNextRepair -= delta;
                if (ticksToNextRepair <= 0)
                {
                    Need_MechEnergy energy = mech.needs?.energy;
                    if (energy != null)
                    {
                        energy.CurLevel -= mech.GetStatValue(StatDefOf.MechEnergyLossPerHP);
                    }

                    MechRepairUtility.RepairTick(mech);
                    ticksToNextRepair = TicksPerHeal;
                }

                pawn.rotationTracker.FaceTarget(mech);
                if (pawn.skills != null)
                {
                    pawn.skills.Learn(SkillDefOf.Crafting, 0.05f * delta);
                }
            };
            repair.AddFinishAction(delegate
            {
                Pawn mech = Mech;
                if (mech == null)
                {
                    return;
                }

                // Leave a partner Tinker that is repairing us alone: ending its job would cut off
                // the repairs we still need. It ends by itself once we are at full health.
                Job mechJob = mech.jobs?.curJob;
                if (mechJob != null && mechJob.def == ApexDefsOf.APM_RepairMech && mechJob.targetA.Thing == pawn)
                {
                    return;
                }

                // Two Tinkers can repair each other, so each one's finish action wants to end the
                // other's repair job. Utils.TryInterruptJob refuses to end a job that is already
                // being cleaned up, which keeps the two from bouncing EndCurrentJob until the
                // stack overflows and the game crashes.
                Utils.TryInterruptJob(mech);
            });
            repair.AddEndCondition(() => (Mech == null || !MechRepairUtility.CanRepair(Mech)) ? JobCondition.Succeeded : JobCondition.Ongoing);
            repair.activeSkill = () => SkillDefOf.Crafting;
            yield return repair;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksToNextRepair, "ticksToNextRepair", 0);
        }
    }
}
