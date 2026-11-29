// PotatoFighter - the quiver's slot labels ("Quiver", "Arrows") in Equipment and Quick Slots' panel, drawn at the same
// size as the panel's equipment slot labels. That mod shrinks its added slots' labels to fit and ends cut-off ones with
// "…", which the game's font lacks (a warning in the log every time the inventory draws); here they're drawn like the
// equipment labels instead: one fixed size, never cut.
using System.Collections.Generic;
using HarmonyLib;
using TMPro;

namespace PotatoFighter
{
    [HarmonyPatch(typeof(InventoryGrid), "UpdateGui")]
    [HarmonyAfter("randyknapp.mods.equipmentandquickslots")]
    internal static class QuiverSlotLabels
    {
        private static readonly AccessTools.FieldRef<InventoryGrid, List<InventoryElement>> Elements =
            AccessTools.FieldRefAccess<InventoryGrid, List<InventoryElement>>("m_elements");
        private static float size;
        private static string quiverText, arrowsText;

        private static void Postfix(InventoryGrid __instance)
        {
            if (!Quivers.Slots.Active || !InventoryGui.instance || __instance != InventoryGui.instance.m_playerGrid || Localization.instance == null) return;
            if (quiverText == null)
            {
                quiverText = Localization.instance.Localize("$potato_quiver_slot");
                arrowsText = Localization.instance.Localize("$potato_quiver_arrows");
            }
            var elements = Elements(__instance);
            if (elements == null) return;
            // The label size: the size every slot label is made at (the equipment slots keep it; only added slots shrink).
            if (size <= 0f)
                foreach (var e in elements)
                {
                    var t = e ? e.transform.Find("binding")?.GetComponent<TMP_Text>() : null;
                    if (t && !t.enableAutoSizing && t.fontSize > 0f) { size = t.fontSize; break; }
                }
            if (size <= 0f) return;
            foreach (var e in elements)
            {
                var t = e ? e.transform.Find("binding")?.GetComponent<TMP_Text>() : null;
                if (!t || !t.isActiveAndEnabled || (t.text != quiverText && t.text != arrowsText)) continue;
                t.enableAutoSizing = false;
                t.fontSize = size;
                t.overflowMode = TextOverflowModes.Overflow;
            }
        }
    }
}
