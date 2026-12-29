#if ENABLE_MONO && !UNITY_EDITOR
using System;
using System.Reflection;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Combat;
using Cosmimera.WorldGen;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Compiles Mono2x JIT code for combat, hit, destructible, chemistry, feedback, and HUD paths once during
    /// loading via <c>GetFunctionPointer()</c> so the first encounter and first hit do not pay compilation spikes.
    /// Purely a runtime warmup: executes no gameplay logic and touches no RNG streams.
    /// </summary>
    internal static class CombatMonoWarmup
    {
        private static bool _done;

        internal static void WarmOnce()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            int compiled = 0;
            int skipped = 0;
            Type[] types =
            {
                typeof(Encounter),
                typeof(Combatant),
                typeof(DamageModel),
                typeof(MoveGeometry),
                typeof(AilmentBook),
                typeof(AilmentTuning),
                typeof(DestructibleTable),
                typeof(ChemistryEngine),
                typeof(HitFeel),
                typeof(CombatAi),
                typeof(AlertRules),
                typeof(RunSession),
                typeof(CombatFeedback),
                typeof(ObjectReactionView),
                typeof(ObjectPhysics),
                typeof(ObjectImpulse),
                typeof(HitFeelDirector),
                typeof(HitstopLedger),
                typeof(WorldObjects),
                typeof(ScatterField),
                typeof(ScatterPlanner),
                typeof(AudioMixerPipeline),
                typeof(PlaceholderCreatureViewFactory),
                typeof(GameHudView),
            };

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                                       BindingFlags.Public | BindingFlags.NonPublic |
                                       BindingFlags.DeclaredOnly;
            for (int t = 0; t < types.Length; t++)
            {
                WarmType(types[t], flags, ref compiled, ref skipped);
            }
#if COSMI_PERF
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            UnityEngine.Debug.Log($"CombatMonoWarmup compiled={compiled} skipped={skipped} ms={ms:F1}");
#endif
        }

        private static void WarmType(Type type, BindingFlags flags, ref int compiled, ref int skipped)
        {
            if (type == null || type.ContainsGenericParameters || type.IsGenericTypeDefinition)
            {
                return;
            }

            PrepareMethods(type.GetMethods(flags), ref compiled, ref skipped);
            PrepareMethods(type.GetConstructors(flags), ref compiled, ref skipped);

            Type[] nested = type.GetNestedTypes(flags);
            for (int i = 0; i < nested.Length; i++)
            {
                WarmType(nested[i], flags, ref compiled, ref skipped);
            }
        }

        private static void PrepareMethods(MethodBase[] methods, ref int compiled, ref int skipped)
        {
            for (int i = 0; i < methods.Length; i++)
            {
                MethodBase m = methods[i];
                if (m.IsAbstract || m.IsGenericMethodDefinition || m.ContainsGenericParameters)
                {
                    skipped++;
                    continue;
                }

                // Skip P/Invoke, extern, and runtime-internal methods that have no IL body.
                MethodImplAttributes impl = m.GetMethodImplementationFlags();
                if ((impl & MethodImplAttributes.InternalCall) != 0 ||
                    (impl & MethodImplAttributes.Runtime) != 0 ||
                    m.GetMethodBody() == null)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    // On Unity's Mono2x runtime, GetFunctionPointer invokes mono_compile_method directly.
                    m.MethodHandle.GetFunctionPointer();
                    compiled++;
                }
                catch (Exception)
                {
                    skipped++;
                }
            }
        }
    }
}
#else
namespace Cosmimera.Bootstrap.Demo
{
    internal static class CombatMonoWarmup
    {
        internal static void WarmOnce() { }
    }
}
#endif
