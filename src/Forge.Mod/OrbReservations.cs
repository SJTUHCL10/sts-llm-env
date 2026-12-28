using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Orbs;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace Forge.Mod;

// Channel awaits EvokeNext before TryEnqueue. Only that forced eviction needs a
// reservation. Explicit evokes and AfterOrbChanneled must see ordinary capacity.
[HarmonyPatch]
internal static class OrbReservations
{
    private static readonly HashSet<OrbQueue> Pending = [];

    internal static int Occupied(OrbQueue queue) => queue.Orbs.Count + (Pending.Contains(queue) ? 1 : 0);
    internal static bool CanChannel(OrbQueue queue) => !Pending.Contains(queue) || Occupied(queue) < queue.Capacity;

    internal static MethodInfo Channel => AccessTools.Method(typeof(OrbCmd), nameof(OrbCmd.Channel),
        [typeof(PlayerChoiceContext), typeof(OrbModel), typeof(Player)]);

    private static MethodBase TargetMethod() => AccessTools.Method(
        Channel.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType, nameof(IAsyncStateMachine.MoveNext));

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var body = instructions.ToList();
        var evoke = AccessTools.Method(typeof(OrbCmd), nameof(OrbCmd.EvokeNext));
        var call = body.Single(i => i.Calls(evoke));
        call.operand = AccessTools.Method(typeof(OrbReservations), nameof(Evict));
        return body;
    }

    private static async Task Evict(PlayerChoiceContext choice, Player player, bool dequeue)
    {
        var queue = player.PlayerCombatState!.OrbQueue;
        // An inner channel can only use a genuinely free slot, so it never
        // initiates a second forced eviction on this queue.
        bool reserved = dequeue && queue.Orbs.Count > 0
            && player.Creature.Powers.Any(p => p is GeneratedEffectPower) && Pending.Add(queue);
        try { await OrbCmd.EvokeNext(choice, player, dequeue); }
        finally { if (reserved) Pending.Remove(queue); }
    }

    // Also cover native cards auto-played by generated rules.
    [HarmonyPatch]
    internal static class NestedChannel
    {
        private static MethodBase TargetMethod() => Channel;
        private static bool Prefix(Player player, ref Task __result)
        {
            if (player.PlayerCombatState?.OrbQueue is not { } queue || CanChannel(queue)) return true;
            __result = Task.CompletedTask;
            return false;
        }
    }

    [HarmonyPatch(typeof(OrbCmd), nameof(OrbCmd.RemoveSlots))]
    internal static class SlotLoss
    {
        private static bool Prefix(Player player, ref int amount)
        {
            if (player.PlayerCombatState?.OrbQueue is not { } queue || !Pending.Contains(queue)) return true;
            amount = Math.Min(amount, queue.Capacity - Occupied(queue));
            return amount > 0;
        }
    }
}
