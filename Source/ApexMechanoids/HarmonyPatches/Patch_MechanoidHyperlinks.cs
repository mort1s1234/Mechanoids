using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Link = Verse.Dialog_InfoCard.Hyperlink;

namespace ApexMechanoids
{
    [HarmonyPatch(typeof(ThingDef), nameof(ThingDef.SpecialDisplayStats))]
    internal static class Patch_MechanoidHyperlinks
    {
        private static readonly AccessTools.FieldRef<StatDrawEntry, IEnumerable<Link>> Links =
            AccessTools.FieldRefAccess<StatDrawEntry, IEnumerable<Link>>("hyperlinks");

        private static class Index
        {
            internal static readonly Dictionary<ThingDef, Link[]> Gestators = new Dictionary<ThingDef, Link[]>();
            internal static readonly Dictionary<ThingDef, Link[]> Chargers = new Dictionary<ThingDef, Link[]>();
            internal static readonly Dictionary<ThingDef, Link[]> Gestates = new Dictionary<ThingDef, Link[]>();
            internal static readonly Dictionary<ThingDef, Link[]> Charges = new Dictionary<ThingDef, Link[]>();

            static Index()
            {
                var recipes = new HashSet<RecipeDef>(MechanitorUtility.MechRecipes);
                var mechs = DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.race?.IsMechanoid == true).ToList();
                foreach (var charger in MechanitorUtility.MechRechargers)
                    Add(Charges, charger, mechs.Where(m => Building_MechCharger.IsCompatibleWithCharger(charger, m)));

                foreach (var building in DefDatabase<ThingDef>.AllDefsListForReading)
                    if (building.IsWorkTable)
                        Add(Gestates, building, building.AllRecipes.Where(r => recipes.Contains(r) &&
                            (r.gestationCycles > 0 || typeof(Building_MechGestator).IsAssignableFrom(building.thingClass)))
                            .Select(r => r.ProducedThingDef).Where(m => m?.race?.IsMechanoid == true));

                Reverse(Gestates, Gestators);
                Reverse(Charges, Chargers);
            }

            private static void Reverse(Dictionary<ThingDef, Link[]> source, Dictionary<ThingDef, Link[]> target)
            {
                foreach (var group in source.SelectMany(pair => pair.Value, (pair, link) =>
                    new { Mech = (ThingDef)link.def, Building = pair.Key }).GroupBy(x => x.Mech))
                    Add(target, group.Key, group.Select(x => x.Building));
            }

            private static void Add(Dictionary<ThingDef, Link[]> target, ThingDef def, IEnumerable<ThingDef> matches)
            {
                var links = matches.Distinct().OrderBy(d => d.label).Select(d => new Link(d)).ToArray();
                if (links.Length > 0)
                    target[def] = links;
            }
        }

        private static void Postfix(ThingDef __instance, ref IEnumerable<StatDrawEntry> __result)
        {
            if (ModsConfig.BiotechActive && (__instance.race?.IsMechanoid == true ||
                __instance.IsMechRecharger || __instance.IsWorkTable))
                __result = WithLinks(__instance, __result);
        }

        private static IEnumerable<StatDrawEntry> WithLinks(ThingDef def, IEnumerable<StatDrawEntry> entries)
        {
            Index.Gestators.TryGetValue(def, out var gestators);
            Index.Chargers.TryGetValue(def, out var chargers);
            string createdAt = gestators == null ? null : "CreatedAt".Translate().CapitalizeFirst();
            string needed = chargers == null ? null : "StatsReport_RechargerNeeded".Translate().CapitalizeFirst();
            foreach (var entry in entries)
            {
                if (gestators != null && entry.LabelCap == createdAt)
                    Append(entry, gestators);
                if (chargers != null && entry.LabelCap == needed)
                    Append(entry, chargers);
                yield return entry;
            }

            if (Index.Gestates.TryGetValue(def, out var products))
                yield return BuildingRow("APM_CanGestate", products);
            if (Index.Charges.TryGetValue(def, out var users))
                yield return BuildingRow("APM_CanRecharge", users);
        }

        private static void Append(StatDrawEntry entry, Link[] matches)
        {
            var existing = Links(entry)?.ToList() ?? new List<Link>();
            foreach (var match in matches)
                if (!existing.Any(link => link.def == match.def))
                    existing.Add(match);
            Links(entry) = existing;
        }

        private static StatDrawEntry BuildingRow(string key, Link[] matches)
        {
            return new StatDrawEntry(StatCategoryDefOf.Basics, key.Translate(), matches.Length.ToString(),
                (key + "Desc").Translate(), 1100, hyperlinks: matches);
        }
    }
}
