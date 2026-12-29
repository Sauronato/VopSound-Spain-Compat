using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AnchorChain;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace VopSoundSpainCompat
{
    [BepInPlugin("com.marabunta75.vopsound.spaincompat", "VopSound Spain Compatibility", "1.0.2")]
    [BepInDependency("community.realistic-gun-sounds", BepInDependency.DependencyFlags.SoftDependency)]
    public class VopSoundSpainCompatPlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            Logger.LogInfo("VopSound Spain Compatibility 1.0.2 loaded.");
            if (!VopSoundSpainCompatMod.TryApplyPatches())
                StartCoroutine(WaitAndPatch());
        }

        private IEnumerator WaitAndPatch()
        {
            for (int i = 0; i < 40; i++)
            {
                yield return new WaitForSeconds(0.5f);
                if (VopSoundSpainCompatMod.TryApplyPatches())
                    yield break;
            }
            Logger.LogWarning("VopSound.dll was not found after waiting; compatibility patches skipped.");
        }
    }

    public class VopSoundSpainCompatMod : IAnchorChainMod
    {
        private static bool _patched;
        private static MethodInfo _resolveProfileMethod;
        private static bool _resolvingProxy;
        private static readonly Dictionary<string, object> _cachedProfiles = new Dictionary<string, object>();

        private static readonly string[] SpanishCarriers =
        {
            "dedalo", "principe_asturias", "juan_carlos", "galicia"
        };

        public void TriggerEntryPoint()
        {
            TryApplyPatches();
        }

        internal static bool TryApplyPatches()
        {
            if (_patched) return true;
            var vopAsm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "VopSound");
            if (vopAsm == null)
                return false;

            var harmony = new Harmony("com.marabunta75.vopsound.spaincompat");
            var bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            int count = 0;

            void SafePatch(MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
            {
                if (target == null) return;
                try
                {
                    harmony.Patch(target, prefix: prefix, postfix: postfix);
                    count++;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[VopSoundSpainCompat] Skipped patch on {target.DeclaringType?.Name}.{target.Name}: {ex.Message}");
                }
            }

            var isUsTypes = new[]
            {
                "RealisticGunSounds.ClearMountEngageTaskPatch",
                "RealisticGunSounds.ShipFloodingAlarmPatch",
                "RealisticGunSounds.AbandonShipAlarmPatch",
                "RealisticGunSounds.FlightQuartersAirOpsPatch",
                "RealisticGunSounds.HelicopterEngineStartFlightQuartersPatch",
                "RealisticGunSounds.ShipFireAlarmPatch",
                "RealisticGunSounds.VesselMissileAlertPatch",
                "RealisticGunSounds.EmconAnnouncementPatch"
            };

            var isUsPostfix = new HarmonyMethod(typeof(VopSoundSpainCompatMod).GetMethod(nameof(IsUsPostfix), bf));
            foreach (var tn in isUsTypes)
            {
                var m = vopAsm.GetType(tn)?.GetMethod("IsUS", bf, null, new[] { typeof(string) }, null);
                SafePatch(m, postfix: isUsPostfix);
            }

            SafePatch(
                vopAsm.GetType("RealisticGunSounds.GeneralQuartersNationalPatch")
                    ?.GetMethod("HasGqNation", bf, null, new[] { typeof(string) }, null),
                postfix: isUsPostfix);

            SafePatch(
                vopAsm.GetType("RealisticGunSounds.ShipAnnouncementScheduler")
                    ?.GetMethod("English", bf, null, new[] { typeof(Component) }, null),
                postfix: new HarmonyMethod(typeof(VopSoundSpainCompatMod).GetMethod(nameof(EnglishShipPostfix), bf)));

            SafePatch(
                vopAsm.GetType("RealisticGunSounds.ManualShipAudio")
                    ?.GetMethod("CuesFor", bf, null, new[] { typeof(string) }, null),
                prefix: new HarmonyMethod(typeof(VopSoundSpainCompatMod).GetMethod(nameof(CuesForPrefix), bf)));

            var carrierPostfix = new HarmonyMethod(typeof(VopSoundSpainCompatMod).GetMethod(nameof(SpanishCarrierPostfix), bf));
            SafePatch(vopAsm.GetType("RealisticGunSounds.FlightQuartersAirOpsPatch")?.GetMethod("IsCarrierOrTarawa", bf), postfix: carrierPostfix);
            SafePatch(vopAsm.GetType("RealisticGunSounds.HelicopterEngineStartFlightQuartersPatch")?.GetMethod("IsCarrier", bf), postfix: carrierPostfix);
            SafePatch(vopAsm.GetType("RealisticGunSounds.ShipFireAlarmPatch")?.GetMethod("IsCVNOrTarawa", bf), postfix: carrierPostfix);

            _resolveProfileMethod = vopAsm.GetType("RealisticGunSounds.GenericHelicopterDistantLayer")?.GetMethod("ResolveProfile", bf);
            SafePatch(_resolveProfileMethod, postfix: new HarmonyMethod(typeof(VopSoundSpainCompatMod).GetMethod(nameof(ResolveHeliProfilePostfix), bf)));

            SafePatch(
                vopAsm.GetType("RealisticGunSounds.MediumDistantGunLayer")?.GetMethod("IsMediumGun", bf),
                postfix: new HarmonyMethod(typeof(VopSoundSpainCompatMod).GetMethod(nameof(IsMediumGunPostfix), bf)));

            _patched = true;
            Debug.Log($"[VopSoundSpainCompat] Patched {count} VopSound methods cleanly for Spanish Navy mods.");
            return true;
        }

        private static bool IsSpain(string nation)
        {
            if (string.IsNullOrEmpty(nation)) return false;
            return nation.IndexOf("spain", StringComparison.OrdinalIgnoreCase) >= 0
                || nation.IndexOf("spanish", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string TryReadShipNation(Component ship)
        {
            if (ship == null) return null;
            try
            {
                var t = ship.GetType();
                var p = t.GetProperty("Nation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (p != null) return p.GetValue(ship)?.ToString();
                var f = t.GetField("Nation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                     ?? t.GetField("_nation", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) return f.GetValue(ship)?.ToString();
            }
            catch { }
            return null;
        }

        private static bool IsSpanishCarrierName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (var key in SpanishCarriers)
            {
                if (name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static void IsUsPostfix(string __0, ref bool __result)
        {
            if (!__result && IsSpain(__0))
                __result = true;
        }

        private static void EnglishShipPostfix(Component __0, ref bool __result)
        {
            if (!__result && IsSpain(TryReadShipNation(__0)))
                __result = true;
        }

        private static void CuesForPrefix(ref string __0)
        {
            if (IsSpain(__0))
                __0 = "US";
        }

        private static void SpanishCarrierPostfix(Component __1, ref bool __result)
        {
            if (__result || __1 == null) return;
            if (IsSpanishCarrierName(__1.gameObject.name))
            {
                __result = true;
                return;
            }
            if (IsSpain(TryReadShipNation(__1)))
            {
                foreach (var c in __1.GetComponentsInChildren<Component>(true))
                {
                    if (c != null && c.GetType().Name == "FlightDeck")
                    {
                        __result = true;
                        return;
                    }
                }
            }
        }

        private static object GetProxyProfile(string proxyToken)
        {
            if (_cachedProfiles.TryGetValue(proxyToken, out var cached))
                return cached;

            if (_resolveProfileMethod == null) return null;
            GameObject tmp = null;
            try
            {
                _resolvingProxy = true;
                tmp = new GameObject(proxyToken);
                var args = new object[] { tmp.transform, null };
                var profile = _resolveProfileMethod.Invoke(null, args);
                _cachedProfiles[proxyToken] = profile;
                return profile;
            }
            catch
            {
                return null;
            }
            finally
            {
                _resolvingProxy = false;
                if (tmp != null) UnityEngine.Object.DestroyImmediate(tmp);
            }
        }

        private static void ResolveHeliProfilePostfix(Transform __0, ref Transform __1, ref object __result)
        {
            if (__result != null || _resolvingProxy || __0 == null) return;

            Transform cur = __0;
            while (cur != null)
            {
                var n = cur.name;
                if (!string.IsNullOrEmpty(n))
                {
                    string proxy = null;
                    if (n.IndexOf("sh-60", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("sh60", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("seahawk", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("s-55", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        proxy = "sh-3";
                    }
                    else if (n.IndexOf("ab212", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("ab-212", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        proxy = "ah-1";
                    }
                    else if (n.IndexOf("md500", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        proxy = "alouette";
                    }

                    if (proxy != null)
                    {
                        var prof = GetProxyProfile(proxy);
                        if (prof != null)
                        {
                            __1 = cur;
                            __result = prof;
                        }
                        return;
                    }
                }
                cur = cur.parent;
            }
        }

        private static void IsMediumGunPostfix(string __1, ref bool __result)
        {
            if (!__result && !string.IsNullOrEmpty(__1) && __1.IndexOf("ak725", StringComparison.OrdinalIgnoreCase) >= 0)
                __result = true;
        }
    }
}
