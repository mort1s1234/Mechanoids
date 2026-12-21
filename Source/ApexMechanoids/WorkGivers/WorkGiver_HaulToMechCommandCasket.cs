using RimWorld;
using UnityEngine;
using Verse.AI;
using Verse;

namespace ApexMechanoids
{
    public class WorkGiver_HaulToMechCommandCasket : WorkGiver_Scanner
    {
        private const float AutoHaulThreshold = 2.5f;

        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(ApexDefsOf.APM_MechCommandCasket);

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        private static (float needed, bool manual) NutritionToHaul(Building_MechCommandCasket casket, bool forced)
        {
#if !RW_1_6
            if (forced)
            {
                return (Building_MechCommandCasket.NutritionBuffer - casket.NutritionStored, true);
            }
#endif
            return (casket.NutritionNeeded, false);
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!pawn.CanReserve(t, 1, -1, null, forced))
            {
                return false;
            }
            if (pawn.Map.designationManager.DesignationOn(t, DesignationDefOf.Deconstruct) != null)
            {
                return false;
            }
            if (t.IsBurning())
            {
                return false;
            }
            if (!(t is Building_MechCommandCasket building_Casket))
            {
                return false;
            }
            var (needed, manual) = NutritionToHaul(building_Casket, forced);
            if (manual ? needed > 0f : needed >= AutoHaulThreshold)
            {
                if (FindNutrition(pawn, building_Casket, needed, manual).Thing == null)
                {
                    JobFailReason.Is("NoFood".Translate());
                    return false;
                }

                return true;
            }
            return false;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_MechCommandCasket building_Casket))
            {
                return null;
            }
            var (needed, manual) = NutritionToHaul(building_Casket, forced);
            if (needed > 0f)
            {
                ThingCount thingCount = FindNutrition(pawn, building_Casket, needed, manual);
                if (thingCount.Thing != null)
                {
                    Job job = HaulAIUtility.HaulToContainerJob(pawn, thingCount.Thing, t);
                    job.count = Mathf.Min(job.count, thingCount.Count);
                    return job;
                }
            }
            return null;
        }

        private ThingCount FindNutrition(Pawn pawn, Building_MechCommandCasket casket, float needed, bool manual)
        {
            Thing thing = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForGroup(ThingRequestGroup.FoodSourceNotPlantOrTree), PathEndMode.ClosestTouch, TraverseParms.For(pawn), 9999f, Validator);
            if (thing == null)
            {
                return default(ThingCount);
            }
            float count = needed / thing.GetStatValue(StatDefOf.Nutrition);
            int items = manual ? Mathf.FloorToInt(count) : Mathf.CeilToInt(count);
            return new ThingCount(thing, Mathf.Min(thing.stackCount, items));
            bool Validator(Thing x)
            {
                if (x.IsForbidden(pawn) || !pawn.CanReserve(x))
                {
                    return false;
                }
                if (!casket.CanAcceptNutrition(x))
                {
                    return false;
                }
                if (manual)
                {
                    float nutrition = x.GetStatValue(StatDefOf.Nutrition);
                    return nutrition > 0f && nutrition <= needed;
                }
                if (x.def.GetStatValueAbstract(StatDefOf.Nutrition) > needed)
                {
                    return false;
                }
                return true;
            }
        }
    }
}
