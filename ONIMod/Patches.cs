using HarmonyLib;
using UnityEngine;
using Klei.AI; // 可能需要的命名空间

namespace FixSteamTurbineBug
{
    [HarmonyPatch(typeof(SteamTurbine))]
    public static class SteamTurbineFix
    {
        // 1. 阻止未运行时的抽汽
        [HarmonyPatch("Pump")]
        [HarmonyPrefix]
        public static bool PreventPumpWhenNotOperational(SteamTurbine __instance)
        {
            var operational = Traverse.Create(__instance).Field("operational").GetValue<Operational>();
            if (operational != null && !operational.IsOperational)
            {
                return false; // 禁止抽汽
            }
            return true;
        }

        // 2. 读档时处理残留蒸汽，避免小水珠
        [HarmonyPatch("OnSpawn")]
        [HarmonyPostfix]
        public static void OnSpawnPostfix(SteamTurbine __instance)
        {
            var gasStorage = Traverse.Create(__instance).Field("gasStorage").GetValue<Storage>();
            var liquidStorage = Traverse.Create(__instance).Field("liquidStorage").GetValue<Storage>();

            if (gasStorage == null || liquidStorage == null) return;

            // 收集所有残留蒸汽的信息，并记录要删除的物体
            float totalMass = 0f;
            float totalTemp = 0f;
            byte diseaseIdx = 255;      // 改为 byte
            int diseaseCount = 0;
            var itemsToRemove = new System.Collections.Generic.List<GameObject>();

            foreach (var item in gasStorage.items)
            {
                var pe = item.GetComponent<PrimaryElement>();
                if (pe != null && pe.ElementID == __instance.srcElem)
                {
                    totalMass += pe.Mass;
                    // 计算加权平均温度
                    if (totalTemp == 0f)
                        totalTemp = pe.Temperature;
                    else
                        totalTemp = (totalTemp + pe.Temperature) / 2f;

                    // 疾病处理：采用 SimUtil.CalculateFinalDiseaseInfo 更准确，但简单取第一个非255的idx
                    if (diseaseIdx == 255 && pe.DiseaseIdx != 255)
                        diseaseIdx = pe.DiseaseIdx;
                    diseaseCount += pe.DiseaseCount;

                    itemsToRemove.Add(item);
                }
            }

            if (totalMass > 0f)
            {
                // 一次性转化为水并加入液体存储
                liquidStorage.AddLiquid(
                    __instance.destElem,
                    totalMass,
                    __instance.outputElementTemperature,
                    diseaseIdx,           // 现在是 byte 类型
                    diseaseCount,
                    true,
                    true
                );
                // 从 gasStorage 中移除已处理的物品
                foreach (var item in itemsToRemove)
                {
                    gasStorage.items.Remove(item);
                    Util.KDestroyGameObject(item);
                }
                Debug.Log($"[FixSteamTurbine] Converted {totalMass:F3} kg leftover steam to water on load.");
            }
        }
    }
}