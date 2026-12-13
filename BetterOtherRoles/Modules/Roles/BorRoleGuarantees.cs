using System.Security.Cryptography;
using AmongUs.GameOptions;
using BetterOtherRoles.Modules.Admin;
using BetterOtherRoles.Modules.Commands;
using BetterOtherRoles.Modules.Commands.Debug;
using BetterOtherRoles.Modules.Spectators;
using BetterOtherRoles.Options;
using BetterOtherRoles.Roles;
using BetterOtherRoles.Roles.Crewmate;
using BetterOtherRoles.Roles.Impostor;
using HarmonyLib;
using Hazel;
using MiraAPI.GameOptions;
using MiraAPI.Roles;
using MiraAPI.Translation;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using UnityEngine;

namespace BetterOtherRoles.Modules.Roles;

/// <summary>
///     A role or a faction guaranteed to a player for the next game (<see cref="BorRoleGuarantees"/>).
/// </summary>
/// <param name="PlayerId">The player id.</param>
/// <param name="PlayerName">The player name when it was asked.</param>
/// <param name="RoleId">The role, or null for a faction only.</param>
/// <param name="Faction">The faction (the one of the role).</param>
/// <param name="Value">The value typed (Sheriff, Impostor...).</param>
/// <param name="RequesterId">The client id of the admin who asked.</param>
public sealed record BorGuarantee(byte PlayerId, string PlayerName, ushort? RoleId, BorFaction Faction, string Value, int RequesterId);

/// <summary>
///     Roles and factions guaranteed by an admin for the next game only (/set {player} {role | faction | none}:
///     <see cref="Commands.Lobby.SetCommand"/>). Kept by the host, which gives the roles: an admin who is not the host
///     asks it a challenge, signs it with its request (<see cref="BorAdminSignature"/>), and the host answers the admin
///     only. A request that does not fit the settings or the other guarantees is refused; the guarantees are checked
///     again at the start of the game (a dropped one is told to its admin), applied, then forgotten.
///     The assignment (<see cref="Patches.Roles.RoleAssignmentPatches"/>): the guaranteed impostors are impostors and
///     the guaranteed non-impostors are not; the roles drawn are adjusted (a guaranteed role is added or replaces a role
///     not guaranteed, the roles exclusive with it are taken out, a Sheriff comes with a guaranteed Deputy, neutral roles
///     are added for the guaranteed neutrals), then each guaranteed player gets its role, a neutral role, or a role
///     that is not neutral.
/// </summary>
[HarmonyPatch]
public static class BorRoleGuarantees
{
    private const char Separator = '\u001f';
    private const float ChallengeLifetime = 30f;

    // Host: the guarantees, by player id.
    private static readonly Dictionary<byte, BorGuarantee> Guarantees = [];

    // Host: the challenge sent to each admin (client id), and when.
    private static readonly Dictionary<int, (byte[] Challenge, float Time)> Challenges = [];

    // Admin: the request waiting for the challenge of the host.
    private static string? _pending;

    /// <summary>
    ///     Sends a request of the local admin: run at once by the host, signed for another host.
    /// </summary>
    /// <param name="args">The arguments of /set.</param>
    public static void Request(string args)
    {
        Info($"[Guarantee] /set request \"{args}\", run by the host itself: {AmongUsClient.Instance.AmHost}");
        if (AmongUsClient.Instance.AmHost)
        {
            Run(args, AmongUsClient.Instance.ClientId);
            return;
        }

        _pending = args;
        Info("[Guarantee] Asking the host for a challenge");
        Rpc<ChallengeRequestRpc>.Instance.SendTo(PlayerControl.LocalPlayer, AmongUsClient.Instance.HostId, string.Empty);
    }

    // A new lobby (or back from a game): the guarantees of another host are gone.
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
    [HarmonyPostfix]
    public static void OnGameJoinedPostfix()
    {
        Info($"[Guarantee] Game joined: {Guarantees.Count} guarantees and {Challenges.Count} challenges forgotten");
        Guarantees.Clear();
        Challenges.Clear();
        _pending = null;
    }

    // Host: runs a request (list, guarantee or none) and answers the admin.
    private static void Run(string args, int requesterId)
    {
        if (args.Length == 0)
        {
            var list = string.Join(", ", Guarantees.Values.Select(x => $"{x.PlayerName}: {x.Value}"));
            Reply(requesterId, list.Length == 0 ? "ListEmpty" : "List", list);
            return;
        }

        // The value is the last word, in English; the player name is everything before it (spaces included).
        var valueArgs = BorCommandUtils.TakeLastArgument(args, out var typedName);
        if (typedName.Length == 0)
        {
            Reply(requesterId, "Usage");
            return;
        }

        var player = BorCommandUtils.FindPlayer(typedName);
        if (!player)
        {
            Reply(requesterId, "NotFound", typedName);
            return;
        }

        var name = player!.Data.PlayerName;
        var value = BorCommandUtils.Normalize(valueArgs);
        if (value == "none")
        {
            Reply(requesterId, Guarantees.Remove(player.PlayerId) ? "DoneNone" : "NothingToRemove", name);
            return;
        }

        if (!TryParse(value, out var roleId, out var faction, out var typed))
        {
            Reply(requesterId, "Unknown", valueArgs, string.Join(", ", Values()));
            return;
        }

        var guarantee = new BorGuarantee(player.PlayerId, name, roleId, faction, typed, requesterId);
        var refusal = Check(guarantee, Guarantees.Values.Where(x => x.PlayerId != player.PlayerId).ToList(), PlayerCount());
        if (refusal != null)
        {
            Reply(requesterId, refusal.Value.Key, refusal.Value.Args);
            return;
        }

        Guarantees[player.PlayerId] = guarantee;
        Info($"[Guarantee] {name} guaranteed {typed} (role {roleId?.ToString(BetterOtherRolesPlugin.Culture) ?? "none"}, faction {faction}) by client {requesterId}");
        Reply(requesterId, roleId == null ? "DoneFaction" : "DoneRole", name, typed);
    }

    // A role (English name in one word) or a faction.
    private static bool TryParse(string value, out ushort? roleId, out BorFaction faction, out string typed)
    {
        roleId = null;
        faction = BorFaction.Crewmate;
        typed = string.Empty;
        foreach (var candidate in Enum.GetValues<BorFaction>())
        {
            if (BorCommandUtils.Normalize(candidate.ToString()) != value) continue;

            faction = candidate;
            typed = candidate.ToString();
            return true;
        }

        var role = Roles().FirstOrDefault(x => BorCommandUtils.Normalize(SetRoleCommand.GetCommandName(x)) == value);
        if (role == null) return false;

        roleId = (ushort)role.Role;
        faction = BorRoleSelector.GetFaction(role);
        typed = SetRoleCommand.GetCommandName(role);
        return true;
    }

    // The roles and factions that can be typed.
    private static IEnumerable<string> Values() =>
        Enum.GetValues<BorFaction>().Select(x => x.ToString()).Concat(Roles().Select(SetRoleCommand.GetCommandName).OrderBy(x => x)).Append("none");

    // The roles of the mod (not the Spectator).
    private static IEnumerable<RoleBehaviour> Roles() => CustomRoleManager.CustomRoleBehaviours.Where(x => x is IBorRole && !x.IsDead);

    private static int PlayerCount() => BorCommandUtils.GetPlayers().Count(x => !BorSpectators.IsSpectator(x.Data));

    /// <summary>
    ///     Why a guarantee cannot be added to the others (the key of the answer and its values), or null.
    /// </summary>
    private static (string Key, string[] Args)? Check(BorGuarantee guarantee, List<BorGuarantee> others, int players)
    {
        if (RoleAssignmentOptions.IsVanillaRolesOnly) return ("VanillaOnly", []);

        var info = GameData.Instance ? GameData.Instance.GetPlayerById(guarantee.PlayerId) : null;
        if (BorSpectators.IsSpectator(info)) return ("Spectator", [guarantee.PlayerName]);

        var all = others.Append(guarantee).ToList();
        if (guarantee.RoleId is { } roleId && BorRoleSelector.GetModRole(roleId) is { } role)
        {
            var max = MaxCount(role);
            if (max <= 0) return ("RoleDisabled", [guarantee.Value]);
            if (all.Count(x => x.RoleId == roleId) > max) return ("RoleCount", [guarantee.Value, BorCommandUtils.ToText(max)]);

            foreach (var other in others)
            {
                if (other.RoleId is { } otherId && otherId != roleId && BorRoleSelector.GetModRole(otherId) is { } otherRole &&
                    BorRoleSelector.AreExclusive(role, otherRole))
                    return ("Exclusive", [guarantee.Value, other.Value, other.PlayerName]);
            }
        }

        var neutrals = all.Count(x => x.Faction == BorFaction.Neutral);
        if (neutrals > 0 && neutrals > EnabledEntries(BorFaction.Neutral)) return ("NoNeutral", []);

        var impostors = all.Count(x => x.Faction == BorFaction.Impostor);
        var maxImpostors = MaxImpostors(players);
        if (impostors > maxImpostors) return ("TooManyImpostors", [BorCommandUtils.ToText(maxImpostors)]);

        // Enough players left for the impostors of the game.
        var minImpostors = Math.Max(impostors, RoleAssignmentOptions.IsRoleList ? 1 : maxImpostors);
        if (all.Count - impostors > players - minImpostors) return ("TooManyCrewmates", [BorCommandUtils.ToText(players - minImpostors)]);

        if (RoleAssignmentOptions.IsRoleList) return null;

        var options = OptionGroupSingleton<RoleAssignmentOptions>.Instance;
        var limits = new (BorFaction Faction, int Count, float Max)[]
        {
            (BorFaction.Impostor, all.Count(x => x.RoleId != null && x.Faction == BorFaction.Impostor), options.MaxImpostorRoles.Value),
            (BorFaction.Neutral, neutrals, options.MaxNeutralRoles.Value),
            // Filled crewmate roles: no max but the players left, already checked above.
            (BorFaction.Crewmate, all.Count(x => x.RoleId != null && x.Faction == BorFaction.Crewmate),
                RoleAssignmentOptions.IsFillingCrewmates ? players : options.MaxCrewmateRoles.Value),
        };
        foreach (var (faction, count, max) in limits)
        {
            if (count > (int)max) return ("FactionMax", [faction.ToString(), BorCommandUtils.ToText((int)max)]);
        }

        return null;
    }

    // How many players can have the role: its count in the settings, 1 for a dependent role of an enabled main role.
    private static int MaxCount(RoleBehaviour role)
    {
        var options = GameOptionsManager.Instance.CurrentGameOptions.RoleOptions;
        if (!CustomRoleUtils.CanSpawnOnCurrentMode(role)) return 0;
        if (role is NiceGuesserRole) return BorGuesserSpawn.CanBeNice ? 1 : 0;
        if (role is EvilGuesserRole) return BorGuesserSpawn.CanBeEvil ? 1 : 0;
        if (GetMain(role) is { } main) return MaxCount(main) > 0 ? 1 : 0;

        return options.GetChancePerGame(role.Role) > 0 ? options.GetNumPerGame(role.Role) : 0;
    }

    // The main role whose dependent role this is, when it has its dependent role (Sheriff for the Deputy).
    private static RoleBehaviour? GetMain(RoleBehaviour role) =>
        CustomRoleManager.CustomRoleBehaviours.FirstOrDefault(x =>
            x is IHasDependentRole { DependentRoleId: { } id } main && id == (ushort)role.Role && main.DependentRoleChance > 0);

    // How many roles of a faction can be in a game.
    private static int EnabledEntries(BorFaction faction) => Roles().Where(x => BorRoleSelector.GetFaction(x) == faction).Sum(MaxCount);

    // The most impostors a game can have: the setting with the min/max, up to 3 (and below the crewmates) with the role list.
    private static int MaxImpostors(int players)
    {
        var max = Math.Max(1, Math.Min(3, (players - 1) / 2));
        return RoleAssignmentOptions.IsRoleList ? max : Math.Clamp(GameOptionsManager.Instance.CurrentGameOptions.NumImpostors, 1, max);
    }

    /// <summary>
    ///     Host, start of the assignment: the guarantees of the players in the game that still fit the settings (the
    ///     others are told to their admin), then forgotten.
    /// </summary>
    /// <param name="players">The players getting a role.</param>
    /// <returns>The guarantees, by player id.</returns>
    public static Dictionary<byte, BorGuarantee> TakeForGame(List<NetworkedPlayerInfo> players)
    {
        var kept = new Dictionary<byte, BorGuarantee>();
        foreach (var guarantee in Guarantees.Values)
        {
            var inGame = players.Any(x => x.PlayerId == guarantee.PlayerId && x.PlayerName == guarantee.PlayerName);
            var refusal = inGame ? Check(guarantee, [.. kept.Values], players.Count) : ("Left", Array.Empty<string>());
            Info($"[Guarantee] Game start: {guarantee.PlayerName} -> {guarantee.Value}, in game {inGame}, refusal {refusal?.Key ?? "none"}");
            if (refusal == null)
            {
                kept[guarantee.PlayerId] = guarantee;
                continue;
            }

            Reply(guarantee.RequesterId, "Dropped", guarantee.PlayerName, guarantee.Value);
        }

        Guarantees.Clear();
        return kept;
    }

    /// <summary>
    ///     The impostor count with the guarantees: at least the guaranteed impostors, leaving room for the guaranteed
    ///     non-impostors.
    /// </summary>
    public static int AdjustImpostorCount(int count, int players, Dictionary<byte, BorGuarantee> guarantees)
    {
        var impostors = guarantees.Values.Count(x => x.Faction == BorFaction.Impostor);
        var others = guarantees.Count - impostors;
        Info($"[Guarantee] Impostor count {count} with {impostors} guaranteed impostors and {others} other guarantees ({players} players): {Math.Max(impostors, Math.Min(Math.Max(count, impostors), players - others))}");
        return Math.Max(impostors, Math.Min(Math.Max(count, impostors), players - others));
    }

    /// <summary>
    ///     Gets whether a player must be an impostor (true), must not be one (false), or is free (null).
    /// </summary>
    public static bool? IsImpostor(Dictionary<byte, BorGuarantee> guarantees, byte playerId) =>
        guarantees.TryGetValue(playerId, out var guarantee) ? guarantee.Faction == BorFaction.Impostor : null;

    /// <summary>
    ///     Adjusts the roles drawn: each guaranteed role is in its list (added, or replacing a role not guaranteed), with
    ///     the main role of a guaranteed dependent role; the roles exclusive with them are taken out; neutral roles are
    ///     added for the players guaranteed neutral.
    /// </summary>
    /// <param name="impostorRoles">The impostor roles drawn.</param>
    /// <param name="crewmateRoles">The neutral and crewmate roles drawn.</param>
    /// <param name="impostors">The impostor players.</param>
    /// <param name="crewmates">The other players.</param>
    /// <param name="guarantees">The guarantees of the game.</param>
    public static void AdjustRoles(List<ushort> impostorRoles, List<ushort> crewmateRoles, int impostors, int crewmates, Dictionary<byte, BorGuarantee> guarantees)
    {
        if (guarantees.Count == 0) return;

        var impostorList = impostorRoles.Select(x => (Id: x, Kept: false)).ToList();
        var crewmateList = crewmateRoles.Select(x => (Id: x, Kept: false)).ToList();

        var required = guarantees.Values.Where(x => x.RoleId != null).Select(x => x.RoleId!.Value).ToList();
        foreach (var roleId in required.ToList())
        {
            if (BorRoleSelector.GetModRole(roleId) is { } role && GetMain(role) is { } main && !required.Contains((ushort)main.Role))
                required.Add((ushort)main.Role);
        }

        foreach (var roleId in required)
        {
            if (BorRoleSelector.GetModRole(roleId) is not { } role) continue;

            var faction = BorRoleSelector.GetFaction(role);
            var isImpostor = faction == BorFaction.Impostor;
            if (!Place(isImpostor ? impostorList : crewmateList, isImpostor ? impostors : crewmates, roleId, faction))
            {
                Warning($"Guaranteed role {roleId}: no place left in the roles drawn.");
                continue;
            }

            impostorList.RemoveAll(x => !x.Kept && Exclusive(role, x.Id));
            crewmateList.RemoveAll(x => !x.Kept && Exclusive(role, x.Id));
        }

        // A neutral role for each player guaranteed neutral, besides the guaranteed neutral roles.
        var needed = guarantees.Values.Count(x => x.Faction == BorFaction.Neutral);
        while (crewmateList.Count(x => IsNeutral(x.Id)) < needed)
        {
            var neutral = Roles()
                .Where(x => BorRoleSelector.GetFaction(x) == BorFaction.Neutral && MaxCount(x) > crewmateList.Count(y => y.Id == (ushort)x.Role) + impostorList.Count(y => y.Id == (ushort)x.Role))
                .Where(x => !crewmateList.Concat(impostorList).Any(y => Exclusive(x, y.Id)))
                .ToList();
            if (neutral.Count == 0 || !Place(crewmateList, crewmates, (ushort)neutral[BorRoleSelector.NextInt(neutral.Count)].Role, BorFaction.Neutral)) break;
        }

        impostorRoles.Clear();
        impostorRoles.AddRange(impostorList.Select(x => x.Id));
        crewmateRoles.Clear();
        crewmateRoles.AddRange(crewmateList.Select(x => x.Id));
        Info($"[Guarantee] Roles adjusted: impostor roles [{string.Join(", ", impostorRoles)}], other roles [{string.Join(", ", crewmateRoles)}]");

        static bool Exclusive(RoleBehaviour role, ushort otherId) =>
            otherId != (ushort)role.Role && BorRoleSelector.GetModRole(otherId) is { } other && BorRoleSelector.AreExclusive(role, other);
    }

    // The role kept in the list: already drawn, added when there is room, or in place of a role not kept (of the same
    // faction first). A main role whose dependent role is in the list (the Sheriff and its Deputy) is replaced last;
    // when it is, its dependent role not kept goes too (no Deputy without a Sheriff).
    private static bool Place(List<(ushort Id, bool Kept)> list, int room, ushort roleId, BorFaction faction)
    {
        var drawn = list.FindIndex(x => x.Id == roleId && !x.Kept);
        if (drawn >= 0)
        {
            list[drawn] = (roleId, true);
            return true;
        }

        if (list.Count < room)
        {
            list.Add((roleId, true));
            return true;
        }

        var free = Enumerable.Range(0, list.Count).Where(i => !list[i].Kept).ToList();
        if (free.Count == 0) return false;

        var notMain = free.Where(i => !HasDependentIn(list, list[i].Id)).ToList();
        if (notMain.Count > 0) free = notMain;

        var sameFaction = free.Where(i => BorRoleSelector.GetModRole(list[i].Id) is { } x && BorRoleSelector.GetFaction(x) == faction).ToList();
        var choices = sameFaction.Count > 0 ? sameFaction : free;
        var index = choices[BorRoleSelector.NextInt(choices.Count)];
        var replaced = list[index].Id;
        list[index] = (roleId, true);
        Info($"[Guarantee] Role {roleId} placed instead of {replaced} (main roles with their dependent role in the list avoided: {notMain.Count > 0})");

        // The dependent roles not kept of a main role now gone from the list.
        if (BorRoleSelector.GetModRole(replaced) is IHasDependentRole { DependentRoleId: { } dependentId } && list.All(x => x.Id != replaced))
        {
            var removed = list.RemoveAll(x => x.Id == dependentId && !x.Kept);
            Info($"[Guarantee] Main role {replaced} replaced: {removed} dependent role {dependentId} removed");
        }

        return true;
    }

    // Whether the role is a main role whose dependent role is in the list (the Sheriff with its Deputy).
    private static bool HasDependentIn(List<(ushort Id, bool Kept)> list, ushort roleId) =>
        BorRoleSelector.GetModRole(roleId) is IHasDependentRole { DependentRoleId: { } dependentId, DependentRoleChance: > 0 } &&
        list.Any(x => x.Id == dependentId);

    private static bool IsNeutral(ushort roleId) => BorRoleSelector.GetModRole(roleId) is { } role && BorRoleSelector.GetFaction(role) == BorFaction.Neutral;

    /// <summary>
    ///     Gives the roles to the players: the guaranteed roles to their players, a neutral role to each player guaranteed
    ///     neutral, the neutral roles left to players not guaranteed crewmate, the other roles at random, then the
    ///     default role.
    /// </summary>
    /// <param name="players">The players of the side.</param>
    /// <param name="roles">The roles of the side.</param>
    /// <param name="defaultRole">The role of the players left.</param>
    /// <param name="guarantees">The guarantees of the game.</param>
    public static void Assign(List<PlayerControl> players, List<ushort> roles, RoleTypes defaultRole, Dictionary<byte, BorGuarantee> guarantees)
    {
        var left = players.ToList();
        var pool = roles.ToList();
        BorRoleSelector.Shuffle(pool);

        foreach (var player in left.ToList())
        {
            if (!guarantees.TryGetValue(player.PlayerId, out var guarantee)) continue;

            var index = -1;
            if (guarantee.RoleId is { } roleId)
                index = pool.IndexOf(roleId);
            else if (guarantee.Faction == BorFaction.Neutral)
                index = pool.FindIndex(IsNeutral);
            if (index < 0) continue;

            Give(player, pool[index]);
            pool.RemoveAt(index);
        }

        // The neutral roles left never go to a player guaranteed crewmate.
        foreach (var roleId in pool.Where(IsNeutral).ToList())
        {
            var free = left.Where(x => !guarantees.ContainsKey(x.PlayerId)).ToList();
            pool.Remove(roleId);
            if (free.Count > 0)
                Give(free[BorRoleSelector.NextInt(free.Count)], roleId);
        }

        foreach (var roleId in pool)
        {
            if (left.Count == 0) break;

            Give(left[BorRoleSelector.NextInt(left.Count)], roleId);
        }

        foreach (var player in left.ToList())
        {
            Give(player, (ushort)defaultRole);
        }

        void Give(PlayerControl player, ushort roleId)
        {
            left.Remove(player);
            Info($"[Guarantee] Assign: {player.Data?.PlayerName} -> role {(RoleTypes)roleId} (guaranteed: {guarantees.ContainsKey(player.PlayerId)})");
            player.RpcSetRole((RoleTypes)roleId);
        }
    }

    // Host: an answer for the admin who asked, translated on its side.
    private static void Reply(int requesterId, string key, params string[] args)
    {
        Info($"[Guarantee] Reply to client {requesterId}: {key} [{string.Join(", ", args)}]");
        if (requesterId == AmongUsClient.Instance.ClientId)
        {
            Show(key, args);
            return;
        }

        if (PlayerControl.LocalPlayer)
            Rpc<ReplyRpc>.Instance.SendTo(PlayerControl.LocalPlayer, requesterId, string.Join(Separator, [key, .. args]));
    }

    private static void Show(string key, string[] args)
    {
        if (key == "Usage")
        {
            var syntax = BorCommandManager.Find("set")?.Syntax ?? "/set";
            BorCommandUtils.Reply(MiraLocaleManager.Get("BetterOtherRoles.Command.Usage", "Usage: {0}").Replace("{0}", syntax));
            return;
        }

        var text = MiraLocaleManager.Get("BetterOtherRoles.Command.Set." + key, key);
        for (var i = 0; i < args.Length; i++)
        {
            text = text.Replace("{" + i + "}", args[i]);
        }

        BorCommandUtils.Reply(text);
    }

    /// <summary>
    ///     An admin asks the host for a challenge (sent to the host only).
    /// </summary>
    [RegisterCustomRpc((uint)BorRpc.GuaranteeChallengeRequest)]
    public sealed class ChallengeRequestRpc(BetterOtherRolesPlugin plugin, uint id) : PlayerCustomRpc<BetterOtherRolesPlugin, string>(plugin, id)
    {
        public override RpcLocalHandling LocalHandling => RpcLocalHandling.None;

        public override void Write(MessageWriter writer, string? data) => writer.Write(data ?? string.Empty);

        public override string Read(MessageReader reader) => reader.ReadString();

        public override void Handle(PlayerControl innerNetObject, string? data)
        {
            Info($"[Guarantee] Challenge request RPC from {(innerNetObject ? innerNetObject.Data?.PlayerName : "?")}, am host {AmongUsClient.Instance.AmHost}");
            if (!AmongUsClient.Instance.AmHost || !innerNetObject || !PlayerControl.LocalPlayer) return;

            var challenge = RandomNumberGenerator.GetBytes(32);
            Challenges[innerNetObject.OwnerId] = (challenge, Time.time);
            Rpc<ChallengeRpc>.Instance.SendTo(PlayerControl.LocalPlayer, innerNetObject.OwnerId, Convert.ToBase64String(challenge));
        }
    }

    /// <summary>
    ///     The challenge of the host: the admin signs it with its request.
    /// </summary>
    [RegisterCustomRpc((uint)BorRpc.GuaranteeChallenge)]
    public sealed class ChallengeRpc(BetterOtherRolesPlugin plugin, uint id) : PlayerCustomRpc<BetterOtherRolesPlugin, string>(plugin, id)
    {
        public override RpcLocalHandling LocalHandling => RpcLocalHandling.None;

        public override void Write(MessageWriter writer, string? data) => writer.Write(data ?? string.Empty);

        public override string Read(MessageReader reader) => reader.ReadString();

        public override void Handle(PlayerControl innerNetObject, string? data)
        {
            Info($"[Guarantee] Challenge RPC received, from the host {innerNetObject && innerNetObject.OwnerId == AmongUsClient.Instance.HostId}, request pending {_pending != null}");
            if (!innerNetObject || innerNetObject.OwnerId != AmongUsClient.Instance.HostId || _pending == null || data == null) return;

            var request = _pending;
            _pending = null;
            var challenge = Convert.FromBase64String(data);
            var signature = BorAdminSignature.Sign(challenge, request);
            Info($"[Guarantee] Request \"{request}\" signed: {signature != null}");
            if (signature == null)
            {
                Show("NotVerified", []);
                return;
            }

            Rpc<RequestRpc>.Instance.SendTo(PlayerControl.LocalPlayer, AmongUsClient.Instance.HostId,
                string.Join(Separator, data, Convert.ToBase64String(signature), request));
        }
    }

    /// <summary>
    ///     A signed request of an admin (sent to the host only): run when the signature of the challenge is the one of an
    ///     admin.
    /// </summary>
    [RegisterCustomRpc((uint)BorRpc.GuaranteeRequest)]
    public sealed class RequestRpc(BetterOtherRolesPlugin plugin, uint id) : PlayerCustomRpc<BetterOtherRolesPlugin, string>(plugin, id)
    {
        public override RpcLocalHandling LocalHandling => RpcLocalHandling.None;

        public override void Write(MessageWriter writer, string? data) => writer.Write(data ?? string.Empty);

        public override string Read(MessageReader reader) => reader.ReadString();

        public override void Handle(PlayerControl innerNetObject, string? data)
        {
            if (!AmongUsClient.Instance.AmHost || !innerNetObject || data == null) return;

            var requesterId = innerNetObject.OwnerId;
            var parts = data.Split(Separator, 3);
            var known = Challenges.Remove(requesterId, out var sent);
            var verified = false;
            try
            {
                verified = parts.Length == 3 && known && Time.time - sent.Time <= ChallengeLifetime &&
                           Convert.ToBase64String(sent.Challenge) == parts[0] &&
                           BorAdminSignature.Verify(sent.Challenge, parts[2], Convert.FromBase64String(parts[1]));
            }
            catch (FormatException)
            {
                verified = false;
            }

            Info($"[Guarantee] Signed request RPC from {innerNetObject.Data?.PlayerName} (client {requesterId}): parts {parts.Length}, challenge known {known}, verified {verified}");
            if (verified)
                Run(parts[2], requesterId);
            else
                Reply(requesterId, "NotVerified");
        }
    }

    /// <summary>
    ///     The answer of the host to an admin.
    /// </summary>
    [RegisterCustomRpc((uint)BorRpc.GuaranteeReply)]
    public sealed class ReplyRpc(BetterOtherRolesPlugin plugin, uint id) : PlayerCustomRpc<BetterOtherRolesPlugin, string>(plugin, id)
    {
        public override RpcLocalHandling LocalHandling => RpcLocalHandling.None;

        public override void Write(MessageWriter writer, string? data) => writer.Write(data ?? string.Empty);

        public override string Read(MessageReader reader) => reader.ReadString();

        public override void Handle(PlayerControl innerNetObject, string? data)
        {
            Info($"[Guarantee] Reply RPC received, from the host {innerNetObject && innerNetObject.OwnerId == AmongUsClient.Instance.HostId}, admin {BorAdmin.IsAdmin}");
            if (!innerNetObject || innerNetObject.OwnerId != AmongUsClient.Instance.HostId || !BorAdmin.IsAdmin || string.IsNullOrEmpty(data)) return;

            var parts = data.Split(Separator);
            Show(parts[0], parts[1..]);
        }
    }
}
