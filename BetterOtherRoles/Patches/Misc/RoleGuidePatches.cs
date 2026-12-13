using System.Collections;
using System.Reflection;
using System.Text;
using AmongUs.GameOptions;
using BetterOtherRoles.Assets;
using BetterOtherRoles.Modules.Roles;
using BetterOtherRoles.Options.Roles.Crewmate;
using BetterOtherRoles.Roles.Crewmate;
using HarmonyLib;
using MiraAPI.GameOptions;
using MiraAPI.Modifiers.Types;
using MiraAPI.Modifiers;
using MiraAPI.Roles;
using MiraAPI.Translation;
using MiraAPI.Utilities.Assets;
using MiraAPI;
using Reactor.Utilities.Extensions;
using Rewired;
using TMPro;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BetterOtherRoles.Patches.Misc;

/// <summary>
///     Role guide (Match Info guide of MiraAPI 0.6.0), one nested class per part:
///     - <see cref="RolesTab"/>: roles tab (tabs below the guide on narrow screens, search without accents, Deputy counts);
///     - <see cref="SettingsTab"/>: settings tab ("Roles" and "Modifiers" pages, vanilla settings in the search);
///     - <see cref="RoleBanner"/>: group headers and role banners of the settings tab (spawn chance, open on click);
///     - <see cref="SettingsTitle"/>: titles "{Group} (3/5)" of the settings pages;
///     - <see cref="SearchText"/>: search without case nor accents, shared by both tabs;
///     - <see cref="BackButton"/>: back and close buttons in the title bar of the guide;
///     - <see cref="LastPage"/>: the guide opens again on the last page seen;
///     - <see cref="OverSettings"/>: the lobby settings view is closed before the guide opens;
///     - <see cref="GamepadNavigation"/>: every button of the window reachable with a gamepad, lists scrolled to it.
/// </summary>
public static class RoleGuidePatches
{
    /// <summary>
    ///     Role guide (Match Info) of MiraAPI 0.6.0.
    /// </summary>
    [HarmonyPatch(typeof(MiraAPI.Patches.RoleGuidePatches))]
    public static class RolesTab
    {
        private static readonly FieldInfo RoleEntriesField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "RoleEntries");
        private static readonly FieldInfo RolesScrollerField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_rolesScroller");
        private static readonly FieldInfo SearchBoxField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_searchBoxTmp");
        private static readonly MethodInfo ShouldShowPanelMethod = AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "ShouldShowPanel");
        private static readonly PropertyInfo PanelProperty =
            AccessTools.Property(AccessTools.Inner(typeof(MiraAPI.Patches.RoleGuidePatches), "DetailedPanel"), "Panel");

        // Below this screen ratio (16:10 = 1.6, 4:3 = 1.33), the tabs on the sides of the guide are off screen.
        private const float MinSideTabsAspectRatio = 1.5f;

        /// <summary>
        ///     On narrow screens, the tabs on the left or right side of the guide are off screen and cannot be clicked:
        ///     put them below the guide, whatever the MiraAPI local setting.
        /// </summary>
        [HarmonyPatch("SetUpTabGrids")]
        [HarmonyPrefix]
        public static void SetUpTabGridsPrefix(ref MatchInfoTabPos position)
        {
            if ((float)Screen.width / Screen.height < MinSideTabsAspectRatio)
                position = MatchInfoTabPos.Below;
        }

        /// <summary>
        ///     The roles tab search compares the names shown with their accents: also accept them without case nor accents
        ///     ("sherif" finds "Shérif"), in the game language only, as the settings tab search (<see cref="SearchText"/>).
        /// </summary>
        [HarmonyPatch("MatchesSearch")]
        [HarmonyPostfix]
        public static void MatchesSearchPostfix(object entry, string searchText, ref bool __result)
        {
            if (__result || searchText.Length == 0) return;

            var role = Traverse.Create(entry).Property("Role").GetValue<RoleBehaviour>();
            if (role == null) return;

            var name = role is ICustomRole customRole ? customRole.RoleName : role.NiceName;
            __result = SearchText.Matches(name, searchText);
        }

        /// <summary>
        ///     The Deputy is not drawn by MiraAPI (count 0), it comes with the Sheriff: show its real values,
        ///     taken from the Sheriff options (1 at DeputyChance %, when the Sheriff has a Deputy).
        ///     Same for the Guessers, which come from the Guesser setting (<see cref="BorGuesserSpawn"/>).
        /// </summary>
        [HarmonyPatch("ComputeCounts")]
        [HarmonyPostfix]
        public static void ComputeCountsPostfix(object entry)
        {
            var traverse = Traverse.Create(entry);
            var role = traverse.Property("Role").GetValue<RoleBehaviour>();
            if (role == null) return;

            int amount;
            int chance;
            if (BorGuesserSpawn.IsGuesser(role))
            {
                // Both Guessers come from the Guesser setting (the Nice Guesser entry), at the Guesser chance.
                var canSpawn = role is NiceGuesserRole ? BorGuesserSpawn.CanBeNice : BorGuesserSpawn.CanBeEvil;
                amount = canSpawn ? 1 : 0;
                chance = amount > 0 ? BorGuesserSpawn.Chance : 0;
                Info($"[Guesser] guide counts: {role.GetType().Name} {amount} at {chance} %"); // Development Debug Log
            }
            else if ((ushort)role.Role == RoleId.Get<DeputyRole>())
            {
                // Only with a Sheriff that can be drawn.
                var roleOptions = GameOptionsManager.Instance.CurrentGameOptions.RoleOptions;
                var sheriff = (RoleTypes)RoleId.Get<SheriffRole>();
                var hasSheriff = roleOptions.GetNumPerGame(sheriff) > 0 && roleOptions.GetChancePerGame(sheriff) > 0;
                var options = OptionGroupSingleton<SheriffOptions>.Instance;
                amount = options.HasDeputy && hasSheriff ? 1 : 0;
                chance = amount > 0 ? (int)options.DeputyChance.Value : 0;
                Info($"[Deputy] guide counts: Sheriff drawn {hasSheriff}, has Deputy {options.HasDeputy}: {amount} at {chance} %"); // Development Debug Log
            }
            else
            {
                return;
            }

            var canShow = (bool)ShouldShowPanelMethod.Invoke(null, [null, amount == 0 || chance == 0, false])!;

            traverse.Property("Amount").SetValue(amount);
            traverse.Property("Chance").SetValue(chance);
            traverse.Property("Likelihood").SetValue((float)(amount * chance));
            traverse.Property("CanShow").SetValue(canShow);
            traverse.Property("Visible").SetValue(canShow);
        }

        /// <summary>
        ///     Fixes a MiraAPI 0.6.0 bug: after each refresh, RemoveUntrackedRolePanels destroys the panels missing from its
        ///     own list, but compares them by reference. Il2Cpp gives new C# wrappers on each GetComponentsInChildren, so its
        ///     own panels are seen as untracked and destroyed: the list shows up for a moment, then disappears.
        ///     Same method, compared by native pointer.
        /// </summary>
        [HarmonyPatch("RemoveUntrackedRolePanels")]
        [HarmonyPrefix]
        public static bool RemoveUntrackedRolePanelsPrefix(ref bool __result)
        {
            var scroller = RolesScrollerField.GetValue(null) as Scroller;
            if (scroller == null || !scroller.Inner)
            {
                __result = false;
                return false;
            }

            var trackedPanels = new HashSet<IntPtr>();
            foreach (var entry in (IEnumerable)RoleEntriesField.GetValue(null)!)
            {
                if (PanelProperty.GetValue(entry) is MatchInfoRolePanel panel && panel)
                    trackedPanels.Add(panel.Pointer);
            }

            var removed = new List<string>();
            foreach (var panel in scroller.Inner.GetComponentsInChildren<MatchInfoRolePanel>(true))
            {
                if (trackedPanels.Contains(panel.Pointer)) continue;

                removed.Add(panel.roleName ? panel.roleName.text : panel.name);
                panel.gameObject.Destroy();
            }

            if (removed.Count > 0)
                Warning($"[RoleGuide] Removed {removed.Count} untracked role panel(s): {string.Join(", ", removed)}");

            __result = true;
            return false;
        }

        /// <summary>
        ///     The search box of the guide (copy of the chat box) puts its caret in the middle while it is empty: at the
        ///     left, as in our other boxes.
        /// </summary>
        [HarmonyPatch("Initialize")]
        [HarmonyPostfix]
        public static void InitializePostfix()
        {
            if (SearchBoxField.GetValue(null) is TextBoxTMP box)
                TextBoxPatches.FixCaret(box);
        }
    }

    /// <summary>
    ///     Settings tab of the MiraAPI 0.6.0 role guide (Match Info). MiraAPI only lists the vanilla settings and the
    ///     option groups not linked to a role, and only searches in these groups. Added here:
    ///     - a "Roles" page (count and chance of each role, then its options) and a "Modifiers" page (when there are any);
    ///     - the vanilla settings in the search results.
    ///     The page and entry types are internal to MiraAPI: they are created by reflection.
    /// </summary>
    [HarmonyPatch]
    public static class SettingsTab
    {
        private static readonly Assembly MiraAssembly = typeof(MiraPluginManager).Assembly;
        private static readonly Type PagesType = MiraAssembly.GetType("MiraAPI.Utilities.GuideOptionPages", true)!;
        private static readonly Type PageType = MiraAssembly.GetType("MiraAPI.Utilities.GuideOptionPage", true)!;
        private static readonly Type EntryType = MiraAssembly.GetType("MiraAPI.Utilities.GuideOptionEntry", true)!;
        private static readonly MethodInfo TryCreateEntryMethod = AccessTools.Method(PagesType, "TryCreateEntry");
        private static readonly MethodInfo GetModSearchTermsMethod = AccessTools.Method(PagesType, "GetModSearchTerms");
        private static readonly PropertyInfo PluginManagerInstanceProperty = AccessTools.Property(typeof(MiraPluginManager), "Instance");
        private static readonly PropertyInfo RegisteredPluginsProperty = AccessTools.Property(typeof(MiraPluginManager), "RegisteredPlugins");

        private static readonly PropertyInfo PageEntriesProperty = AccessTools.Property(PageType, "Entries");
        private static readonly PropertyInfo EntryGroupProperty = AccessTools.Property(EntryType, "Group");
        private static readonly PropertyInfo EntryTitleProperty = AccessTools.Property(EntryType, "Title");
        private static readonly PropertyInfo EntryGroupNameProperty = AccessTools.Property(EntryType, "GroupName");
        private static readonly PropertyInfo EntryValueProperty = AccessTools.Property(EntryType, "Value");

        private static readonly VanillaGuideGroup VanillaGroup = new();


        private static object CreateEntry(string title, string value, AbstractOptionGroup group, string groupName, string abbreviation, IReadOnlyList<string> terms)
        {
            return Activator.CreateInstance(EntryType, title, value, group, groupName, abbreviation, terms)!;
        }

        [HarmonyPatch]
        public static class BuildPagesPatch
        {
            public static MethodBase TargetMethod()
            {
                return AccessTools.Method(PagesType, "BuildPages");
            }

            public static void Postfix(IList __result)
            {
                var plugins = (MiraPluginInfo[])RegisteredPluginsProperty.GetValue(PluginManagerInstanceProperty.GetValue(null))!;

                var rolesPage = BuildPage(
                    plugins,
                    group => group.OptionableType != null && typeof(ICustomRole).IsAssignableFrom(group.OptionableType),
                    MiraLocaleManager.Get("BetterOtherRoles.Guide.RolesPage", "Roles"),
                    withRoleSpawn: true);
                if (rolesPage != null)
                    __result.Add(rolesPage);

                var modifiersPage = BuildPage(
                    plugins,
                    group => group.OptionableType != null && typeof(BaseModifier).IsAssignableFrom(group.OptionableType),
                    MiraLocaleManager.Get("BetterOtherRoles.Guide.ModifiersPage", "Modifiers"),
                    withRoleSpawn: false);
                if (modifiersPage != null)
                    __result.Add(modifiersPage);
            }

            private static object? BuildPage(
                IEnumerable<MiraPluginInfo> plugins,
                Func<AbstractOptionGroup, bool> filter,
                string title,
                bool withRoleSpawn)
            {
                var entries = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(EntryType))!;
                var groups = new List<AbstractOptionGroup>();
                var searchTerms = new List<string>();
                MiraPluginInfo? firstPlugin = null;

                foreach (var plugin in plugins)
                {
                    var abbreviation = plugin.MiraPlugin.GetAbbreviatedModName();
                    foreach (var group in plugin.OptionGroups.Where(filter).Where(SafeGroupVisible))
                    {
                        var role = withRoleSpawn ? plugin.Roles.Values.OfType<ICustomRole>().FirstOrDefault(x => x.GetType() == group.OptionableType) : null;
                        if (withRoleSpawn && (role == null || role.Configuration.HideSettings)) continue;

                        // Roles and game modifiers get a banner with their spawn chance (RoleBanner).
                        var hasBanner = role != null || plugin.Modifiers.OfType<GameModifier>().Any(x => x.GetType() == group.OptionableType);
                        var groupName = group.GroupName.Translate();
                        var terms = (IReadOnlyList<string>)GetModSearchTermsMethod.Invoke(null, [plugin, group])!;
                        var count = entries.Count;

                        // Folded banner: no options, everything stays searchable.
                        var showOptions = !hasBanner || RoleBanner.IsExpanded(group) || RoleBanner.IsSearching;
                        foreach (var option in group.Children.Where(x => showOptions && SafeOptionVisible(x)))
                        {
                            var entry = TryCreateEntryMethod.Invoke(null, [option, group, groupName, abbreviation, terms]);
                            if (entry != null)
                                entries.Add(entry);
                        }

                        // MiraAPI only draws a group header above rows: a hidden placeholder row keeps the banner.
                        if (hasBanner && entries.Count == count)
                            entries.Add(CreateEntry(RoleBanner.PlaceholderTitle, string.Empty, group, groupName, abbreviation, terms));

                        if (entries.Count > count)
                        {
                            groups.Add(group);
                            searchTerms.AddRange(terms);
                            firstPlugin ??= plugin;
                        }
                    }
                }

                if (groups.Count == 0) return null;

                var page = Activator.CreateInstance(
                    PageType,
                    groups[0],
                    title,
                    int.MaxValue,
                    int.MaxValue,
                    groups[0].GroupPriority,
                    2,
                    firstPlugin!.MiraPlugin.GetAbbreviatedModName(),
                    (IReadOnlyList<string>)searchTerms.Distinct().ToList(),
                    entries)!;

                // Several groups: MiraAPI then shows the group of each entry, as a header.
                var pageGroups = (List<AbstractOptionGroup>)AccessTools.Property(PageType, "Groups").GetValue(page)!;
                pageGroups.AddRange(groups.Skip(1));
                return page;
            }

            private static bool SafeGroupVisible(AbstractOptionGroup group)
            {
                try
                {
                    return group.GroupVisible();
                }
                catch (Exception)
                {
                    return false;
                }
            }

            private static bool SafeOptionVisible(IModdedOption option)
            {
                try
                {
                    return option.Visible();
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        [HarmonyPatch]
        public static class SearchPatch
        {
            public static MethodBase TargetMethod()
            {
                return AccessTools.Method(PagesType, "Search");
            }

            /// <summary>
            ///     Search of our own instead of MiraAPI's: MiraAPI also matches the mod "search terms" (plugin name, code
            ///     namespaces: "role" finds "BetterOtherRoles") and then lists every option of the page. Here, as MiraAPI
            ///     ranks them: same title, then title, then group or role name, then value; without case nor accents, in the
            ///     game language only. The vanilla settings matching the search (all of them, not only MiraAPI's) come first.
            /// </summary>
            public static void Postfix(IList __result, IEnumerable pages, string query)
            {
                query = query.Trim();
                var guide = MatchInfoGuide.Instance;
                __result.Clear();
                if (query.Length == 0 || !guide) return;

                var plugins = (MiraPluginInfo[])RegisteredPluginsProperty.GetValue(PluginManagerInstanceProperty.GetValue(null))!;
                var roles = plugins.SelectMany(x => x.Roles.Values.OfType<ICustomRole>())
                    .GroupBy(x => x.GetType())
                    .ToDictionary(x => x.Key, x => x.First());

                var ranked = new List<(object Entry, int Rank)>();
                foreach (var page in pages)
                {
                    foreach (var entry in (IEnumerable)PageEntriesProperty.GetValue(page)!)
                    {
                        var rank = Rank(entry, query, roles);
                        if (rank < int.MaxValue)
                            ranked.Add((entry, rank));
                    }
                }

                foreach (var (entry, _) in ranked.OrderBy(x => x.Rank))
                {
                    __result.Add(entry);
                }

                var groupName = VanillaGroup.GroupName;
                var index = 0;
                foreach (var (title, value) in SearchText.GetVanillaSettings())
                {
                    if (SearchText.Matches(title, query) || SearchText.Matches(value, query))
                        __result.Insert(index++, CreateEntry(title, value, VanillaGroup, groupName, "AU", []));
                }
            }

            private static int Rank(object entry, string query, Dictionary<Type, ICustomRole> roles)
            {
                var group = (AbstractOptionGroup)EntryGroupProperty.GetValue(entry)!;
                var title = (string)EntryTitleProperty.GetValue(entry)!;
                if (SearchText.Equal(title, query)) return 0;

                if (SearchText.Matches(title, query)) return 1;

                var groupName = (string)EntryGroupNameProperty.GetValue(entry)!;
                if (SearchText.Matches(groupName, query) ||
                    (group.OptionableType != null && roles.TryGetValue(group.OptionableType, out var role) && SearchText.Matches(role.RoleName, query)))
                    return 2;

                return SearchText.Matches((string)EntryValueProperty.GetValue(entry)!, query) ? 3 : int.MaxValue;
            }
        }

        /// <summary>
        ///     Group shown as header of the vanilla settings in the search results. Not registered in MiraAPI.
        /// </summary>
        [MiraIgnore]
        private sealed class VanillaGuideGroup : AbstractOptionGroup
        {
            public override string GroupName => MiraLocaleManager.Get("BetterOtherRoles.Guide.VanillaGroup", "Among Us");
        }
    }

    /// <summary>
    ///     Headers of the settings tab of the role guide (<see cref="SettingsTab"/>): every MiraAPI group header
    ///     becomes rectangular, in the group color. On the "Roles" and "Modifiers" pages, the header of each role or
    ///     game modifier is a banner in its color, with its spawn chance and "click to open" / "click to close". Folded (default): the banner only;
    ///     open: the role options too. During a search, everything is shown and the banners cannot be clicked.
    /// </summary>
    [HarmonyPatch]
    public static class RoleBanner
    {
        private static readonly Assembly MiraAssembly = typeof(MiraPluginManager).Assembly;
        private static readonly Type RowType = MiraAssembly.GetType("MiraAPI.Utilities.AdvancedSettingsRow", true)!;
        private static readonly PropertyInfo RowGroupProperty = AccessTools.Property(RowType, "Group");
        private static readonly MethodInfo RefreshSettingsTabMethod = AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "RefreshSettingsTab");
        private static readonly MethodInfo GetSearchTextMethod = AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "GetSearchText");

        /// <summary>
        ///     Title of the hidden row under a folded banner (MiraAPI draws no header for a group without rows).
        /// </summary>
        public const string PlaceholderTitle = "⁣";

        private const string HintName = "BorBannerHint";

        // Width of the banners, relative to the MiraAPI headers (they end at the second settings column).
        private const float BannerWidthRatio = 0.75f;

        // Space between the right text of a banner and its right edge, in banner local units.
        private const float HintPadding = 0.15f;

        // Gap MiraAPI adds between two groups of a settings page.
        private const float GroupGap = 0.2f;

        // Part of that gap removed under a folded banner: the folded banners are closer to each other.
        private const float FoldedGapReduction = 0.1f;

        // Open banners, kept while the game runs.
        private static readonly HashSet<Type> ExpandedRoles = [];

        private static Sprite? _bannerSprite;

        /// <summary>
        ///     Gets a value indicating whether a search is typed in the guide (all the options are then listed).
        /// </summary>
        public static bool IsSearching => ((string)GetSearchTextMethod.Invoke(null, null)!).Trim().Length > 0;

        public static bool IsExpanded(AbstractOptionGroup group)
        {
            return group.OptionableType != null && ExpandedRoles.Contains(group.OptionableType);
        }

        public static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(MiraAPI.Utilities.Helpers),
                "CreateAdvancedSettingsPage",
                [typeof(Scroller), typeof(List<>).MakeGenericType(RowType), typeof(int), typeof(bool)]);
        }

        /// <summary>
        ///     MiraAPI creates one header per group, in the order of the rows: restyle them.
        /// </summary>
        public static void Postfix(GameObject __result, IList settings)
        {
            var groups = settings.Cast<object>()
                .Select(x => (AbstractOptionGroup?)RowGroupProperty.GetValue(x))
                .Where(x => x != null)
                .Distinct()
                .ToList();
            var headers = __result.GetComponentsInChildren<CategoryHeaderMasked>(true);
            if (headers.Length != groups.Count) return;

            var banners = GetBanners();
            var searching = IsSearching;
            for (var i = 0; i < headers.Length; i++)
            {
                var group = groups[i]!;

                // MiraAPI copies the header of the previous page: always remove what was added to it.
                CleanHeader(headers[i]);
                if (group.OptionableType != null && banners.TryGetValue(group.OptionableType, out var banner))
                {
                    MakeBanner(headers[i], group.OptionableType, banner.Color, banner.Chance, searching);
                }
                else
                {
                    // Other groups (vanilla settings, dev options...): same rectangular look, without spawn chance nor click.
                    MakeRectangular(headers[i], group.GroupColor);
                }
            }

            HidePlaceholderRows(__result.transform);
        }

        /// <summary>
        ///     Hides the placeholder rows of the folded banners (one line each) and moves what is below them up.
        ///     MiraAPI places the headers and rows one line (or more) under the other, with a 0.2 gap between groups.
        /// </summary>
        private static void HidePlaceholderRows(Transform page)
        {
            var children = Enumerable.Range(0, page.childCount).Select(page.GetChild).ToList();
            var headerIndexes = children.Select((x, i) => (x, i)).Where(x => x.x.GetComponent<CategoryHeaderMasked>()).Select(x => x.i).ToList();

            // Measured on the places given by MiraAPI: the headers above are already moved up.
            var originalY = children.Select(x => x.localPosition.y).ToList();
            var shift = 0f;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (shift > 0f)
                    child.localPosition += new Vector3(0f, shift, 0f);

                var row = child.GetComponent<NumberOption>();
                if (!row || row.TitleText.text != PlaceholderTitle) continue;

                child.gameObject.SetActive(false);

                // Header of this row, and the next one: they are 2 lines + the gap apart, 1 line + the gap once hidden.
                var header = headerIndexes.LastOrDefault(x => x < i, -1);
                var next = headerIndexes.FirstOrDefault(x => x > i, -1);
                if (header >= 0 && next >= 0)
                {
                    var line = (originalY[header] - originalY[next] - GroupGap) / 2f;
                    shift += Mathf.Max(line, 0f) + FoldedGapReduction;
                }
            }
        }

        /// <summary>
        ///     MiraAPI only shows the group headers when a page has several groups, side by side: on the "Roles" and "Modifiers"
        ///     pages, always show them, one under the other.
        /// </summary>
        [HarmonyPatch]
        public static class ShowSettingsEntriesPatch
        {
            [HarmonyTargetMethod]
            public static MethodBase ShowSettingsEntriesMethod()
            {
                return AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "ShowSettingsEntries");
            }

            public static void Prefix(IList entries, ref bool showGroup, ref bool groupsAsColumns)
            {
                var entryGroupProperty = AccessTools.Property(entries.GetType().GetGenericArguments()[0], "Group");
                var isRolesPage = entries.Count > 0 && entries.Cast<object>().All(x =>
                    ((AbstractOptionGroup)entryGroupProperty.GetValue(x)!).OptionableType is { } type &&
                    (typeof(ICustomRole).IsAssignableFrom(type) || typeof(BaseModifier).IsAssignableFrom(type)));
                if (isRolesPage)
                {
                    showGroup = true;
                    groupsAsColumns = false;
                }
            }
        }

        /// <summary>
        ///     Color and spawn chance of the roles and game modifiers, by type.
        /// </summary>
        private static Dictionary<Type, (Color Color, int Chance)> GetBanners()
        {
            var plugins = (MiraPluginInfo[])AccessTools.Property(typeof(MiraPluginManager), "RegisteredPlugins")
                .GetValue(AccessTools.Property(typeof(MiraPluginManager), "Instance").GetValue(null))!;
            var roles = plugins.SelectMany(x => x.Roles.Values.OfType<ICustomRole>())
                .Select(x => (Type: x.GetType(), Color: x.RoleColor, Chance: x.GetCount() is null or 0 ? 0 : x.GetChance() ?? 0));
            var modifiers = plugins.SelectMany(x => x.Modifiers.OfType<GameModifier>())
                .Select(x => (Type: x.GetType(), Color: x.GeneralColor, Chance: x.GetAssignmentChance()));
            return roles.Concat(modifiers)
                .GroupBy(x => x.Type)
                .ToDictionary(x => x.Key, x => (x.First().Color, x.First().Chance));
        }

        private static void MakeBanner(CategoryHeaderMasked header, Type roleType, Color color, int spawnChance, bool searching)
        {
            var background = header.Background;
            if (!background) return;

            var textColor = MakeRectangular(header, color);
            var size = background.size;
            var expanded = ExpandedRoles.Contains(roleType);
            if (header.Title)
            {
                // Spawn chance, then (except during a search, where everything is shown) "click to open / close".
                var chance = MiraLocaleManager.Get("BetterOtherRoles.Guide.RoleChanceValue", "{0}%")
                    .Replace("{0}", spawnChance.ToString(System.Globalization.CultureInfo.InvariantCulture));
                var toggleText = MiraLocaleManager.Get(
                    expanded ? "BetterOtherRoles.Guide.ClickToClose" : "BetterOtherRoles.Guide.ClickToOpen",
                    expanded ? "Click to close" : "Click to open");

                var hint = Object.Instantiate(header.Title, header.Title.transform.parent);
                hint.name = HintName;

                // The vanilla translator of the title (only queued for destruction by MiraAPI) would rewrite the text.
                var translator = hint.GetComponent<TextTranslatorTMP>();
                if (translator)
                    Object.DestroyImmediate(translator);

                hint.text = searching ? chance : $"{chance}   ·   {toggleText}";
                hint.horizontalAlignment = HorizontalAlignmentOptions.Right;
                hint.enableWordWrapping = false;
                hint.overflowMode = TextOverflowModes.Overflow;
                hint.enableAutoSizing = false;
                hint.fontSize *= 0.7f;
                hint.fontSizeMax = hint.fontSize;
                hint.color = textColor;
                hint.fontMaterial.SetFloat("_StencilComp", 3f);
                hint.fontMaterial.SetFloat("_Stencil", 50f);
                hint.renderer.sortingOrder = header.Title.renderer.sortingOrder;

                // Right edge of the text on the right edge of the banner, a bit inside (pivot on the right).
                var bannerRight = background.transform.TransformPoint(new Vector3((size.x / 2f) - HintPadding, 0f, 0f));
                var rect = hint.rectTransform;
                var localRight = rect.parent.InverseTransformPoint(bannerRight);
                rect.pivot = new Vector2(1f, rect.pivot.y);
                rect.localPosition = new Vector3(localRight.x, rect.localPosition.y, rect.localPosition.z);
            }

            if (searching) return;

            var collider = background.gameObject.GetComponent<BoxCollider2D>() ?? background.gameObject.AddComponent<BoxCollider2D>();
            collider.size = size;
            collider.offset = Vector2.zero;

            var button = background.gameObject.AddComponent<PassiveButton>();
            button.Colliders = new[] { collider };
            button.ClickSound = HudManager.Instance ? HudManager.Instance.MapButton.ClickSound : null;
            button.OnMouseOver = new UnityEvent();
            button.OnMouseOut = new UnityEvent();
            button.OnMouseOver.AddListener((Action)(() => background.color = Color.Lerp(color, Color.white, 0.25f)));
            button.OnMouseOut.AddListener((Action)(() => background.color = color));
            button.OnClick = new UnityEngine.UI.Button.ButtonClickedEvent();
            button.OnClick.AddListener((Action)(() => Toggle(roleType)));
        }

        /// <summary>
        ///     Removes the hint and the click of a banner (left on the headers MiraAPI copies).
        /// </summary>
        private static void CleanHeader(CategoryHeaderMasked header)
        {
            foreach (var oldHint in header.GetComponentsInChildren<TextMeshPro>(true).Where(x => x.name == HintName))
            {
                Object.DestroyImmediate(oldHint.gameObject);
            }

            var oldButton = header.Background ? header.Background.gameObject.GetComponent<PassiveButton>() : null;
            if (oldButton)
                Object.DestroyImmediate(oldButton);
        }

        /// <summary>
        ///     Rectangular header in the given color: a plain white sprite, drawn at the size MiraAPI gave to its rounded one.
        /// </summary>
        /// <returns>The title color, dark on light colors (yellow Sheriff...).</returns>
        private static Color MakeRectangular(CategoryHeaderMasked header, Color color)
        {
            var textColor = color.r * 0.299f + color.g * 0.587f + color.b * 0.114f > 0.6f ? Color.black : Color.white;
            var background = header.Background;
            if (background)
            {
                // Shorter than MiraAPI's header (which goes up to the scroll bar), keeping its left edge
                // (MiraAPI sets the size and positions again on each copy). In local units: the page is still hidden.
                var size = background.size;
                var shrink = size.x * (1f - BannerWidthRatio) * background.transform.localScale.x;
                background.sprite = GetBannerSprite();
                background.drawMode = SpriteDrawMode.Sliced;
                background.size = new Vector2(size.x * BannerWidthRatio, size.y);
                background.transform.localPosition -= new Vector3(shrink / 2f, 0f, 0f);
                background.color = color;
            }

            // The vanilla divider line goes past the banner, onto the scroll bar.
            if (header.Divider)
                header.Divider.gameObject.SetActive(false);

            if (header.Title)
                header.Title.color = textColor;

            return textColor;
        }

        private static void Toggle(Type roleType)
        {
            if (!ExpandedRoles.Remove(roleType))
                ExpandedRoles.Add(roleType);

            RefreshSettingsTabMethod.Invoke(null, [false]);
        }

        private static Sprite GetBannerSprite()
        {
            if (_bannerSprite) return _bannerSprite!;

            var texture = new Texture2D(4, 4);
            var pixels = Enumerable.Repeat(Color.white, 16).ToArray();
            texture.SetPixels(pixels);
            texture.Apply();
            texture.hideFlags |= HideFlags.HideAndDontSave;

            _bannerSprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f, 0, SpriteMeshType.FullRect);
            _bannerSprite.hideFlags |= HideFlags.HideAndDontSave;
            return _bannerSprite;
        }
    }

    /// <summary>
    ///     First page of the settings tab of the guide, out of the lobby settings menu: MiraAPI only shows the 7 vanilla
    ///     settings of the lobby summary (BuildVanillaSettingsEntries reads the rows of the game's guide). Every vanilla
    ///     setting of the current mode instead, with the kill start cooldown under the kill cooldown, as in the settings.
    ///     With the lobby settings menu open, MiraAPI already copies all its rows.
    /// </summary>
    [HarmonyPatch]
    public static class VanillaSettingsPage
    {
        public static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "BuildVanillaSettingsEntries");
        }

        public static void Postfix(ref List<KeyValuePair<string, string>> __result)
        {
            var settings = SearchText.GetVanillaSettings();
            if (settings.Count == 0) return;

            __result = settings.Select(x => new KeyValuePair<string, string>(x.Title, x.Value)).ToList();
        }
    }

    /// <summary>
    ///     Scroll height of the settings tab: MiraAPI measures its rows while the page is still inactive (Helpers
    ///     .CreateAdvancedSettingsPage), when Unity gives empty bounds, and takes the text bounds (in the text's own space)
    ///     as positions: no scrollbar on the first opening, one on pages too short to need it. Measured again here while
    ///     the page is shown, in the frame of the scroller, with the contents put back at the top.
    /// </summary>
    [HarmonyPatch(typeof(MatchInfoGuide), nameof(MatchInfoGuide.Update))]
    public static class SettingsScrollHeight
    {
        private static readonly FieldInfo ScrollerField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_settingsScroller");
        private static readonly FieldInfo PageField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_settingsPageObject");

        public static void Postfix()
        {
            var scroller = ScrollerField.GetValue(null) as Scroller;
            var page = PageField.GetValue(null) as GameObject;
            if (!scroller || !page || !page!.activeInHierarchy) return;

            FitScrollbar(scroller!);

            // In the frame of the scroller (it does not move), contents put back at the top: the scroll does not count.
            var inner = scroller!.Inner;
            var frame = inner.parent;
            var scrolled = inner.localPosition.y - scroller.ContentYBounds.min;
            var mask = scroller.transform.Find("MaskArea")?.GetComponent<SpriteRenderer>();
            var maskBottom = mask ? frame.InverseTransformPoint(mask!.bounds.min).y : -0.75f;

            var bottom = float.PositiveInfinity;
            foreach (var renderer in page.GetComponentsInChildren<SpriteRenderer>())
            {
                if (renderer.enabled && renderer.sprite) bottom = Mathf.Min(bottom, frame.InverseTransformPoint(renderer.bounds.min).y - scrolled);
            }

            foreach (var text in page.GetComponentsInChildren<TextMeshPro>())
            {
                // TMP bounds are in the text's own space (MiraAPI takes them as world positions).
                if (text.enabled && !string.IsNullOrEmpty(text.text))
                    bottom = Mathf.Min(bottom, frame.InverseTransformPoint(text.transform.TransformPoint(text.bounds.min)).y - scrolled);
            }

            var overflow = float.IsPositiveInfinity(bottom) ? 0f : maskBottom - bottom;
            var max = Mathf.Clamp(overflow > 0.05f ? overflow + 0.05f : 0f, 0f, 999f);
            if (Mathf.Abs(scroller.ContentYBounds.max - max) < 0.01f) return;

            scroller.SetYBoundsMax(max);
            if (inner.localPosition.y > max) inner.localPosition = new Vector3(inner.localPosition.x, max, inner.localPosition.z);
            scroller.UpdateScrollBars();
        }

        // Lowest place of the handle: the bottom of its track. MiraAPI copies the scroller of the roles tab, with its
        // handle range, which stops above the bottom of the track.
        private static void FitScrollbar(Scroller scroller)
        {
            var bar = scroller.ScrollbarY;
            if (!bar || !bar.graphic || !bar.trackGraphic || !bar.graphic.enabled) return;

            var space = bar.transform.parent;
            var trackBottom = space.InverseTransformPoint(bar.trackGraphic.bounds.min).y;
            var handleBottom = space.InverseTransformPoint(bar.graphic.bounds.min).y;
            var min = trackBottom + (bar.transform.localPosition.y - handleBottom);
            if (Mathf.Abs(scroller.ScrollbarYBounds.min - min) < 0.01f) return;

            scroller.ScrollbarYBounds.min = min;
            scroller.UpdateScrollBars();
        }
    }

    /// <summary>
    ///     Settings tab of the role guide (Match Info): MiraAPI titles each page "{Group} Settings (3/5)", with "Settings"
    ///     written in English in its code. The title is only the group name in every language: "Salon (3/5)".
    /// </summary>
    [HarmonyPatch]
    public static class SettingsTitle
    {
        private const string SettingsWord = " Settings ";

        public static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "GetSettingsTitle");
        }

        public static void Postfix(ref string __result)
        {
            __result = __result.Replace(SettingsWord, " ", StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Text matching of the role guide search, in the game language: without case nor accents ("maj" finds "Màj",
    ///     "role" finds "Rôle"), and every vanilla setting.
    ///     Accents are removed with a table: the .NET normalization may be missing in the game (invariant globalization).
    /// </summary>
    public static class SearchText
    {
        private static readonly Dictionary<char, string> Folded = BuildFolded();

        /// <summary>
        ///     Checks whether a text contains the query, without case nor accents.
        /// </summary>
        public static bool Matches(string? text, string query)
        {
            return !string.IsNullOrEmpty(text) && Fold(text).Contains(Fold(query), StringComparison.Ordinal);
        }

        /// <summary>
        ///     Checks whether a text is the query, without case nor accents.
        /// </summary>
        public static bool Equal(string? text, string query)
        {
            return !string.IsNullOrEmpty(text) && Fold(text) == Fold(query);
        }

        /// <summary>
        ///     Gets every vanilla game setting of the current mode (MiraAPI only knows the 7 of the lobby summary):
        ///     its title in the game language and its current value.
        /// </summary>
        public static List<(string Title, string Value)> GetVanillaSettings()
        {
            var settings = new List<(string Title, string Value)>();
            var categories = GameManager.Instance ? GameManager.Instance.GameSettingsList?.AllCategories : null;
            var options = GameOptionsManager.Instance?.CurrentGameOptions;
            var translation = TranslationController.Instance;
            if (categories == null || options == null || !translation) return settings;

            // Sabotages and doors of the map, before the settings of the game as in the settings view.
            settings.AddRange(Options.MapSettingsPatches.GuideLines());

            foreach (var category in categories)
            {
                foreach (var setting in category.AllGameSettings)
                {
                    settings.Add((translation.GetString(setting.Title), GetValue(setting, options)));

                    // Start cooldown of the kill, shown under the kill cooldown as in the settings (not a setting of the game).
                    var floatSetting = setting.TryCast<FloatGameSetting>();
                    if (floatSetting && floatSetting!.OptionName == FloatOptionNames.KillCooldown)
                        settings.Add(Options.KillCooldownPatches.StartCooldownLine());
                }
            }

            return settings;
        }

        private static string GetValue(BaseGameSetting setting, AmongUs.GameOptions.IGameOptions options)
        {
            try
            {
                if (setting.TryCast<FloatGameSetting>() is { } floatSetting)
                    return floatSetting.GetValueString(options.GetFloat(floatSetting.OptionName));

                if (setting.TryCast<IntGameSetting>() is { } intSetting)
                    return intSetting.GetValueString(options.GetInt(intSetting.OptionName));

                if (setting.TryCast<CheckboxGameSetting>() is { } boolSetting)
                    return boolSetting.GetValueString(options.GetBool(boolSetting.OptionName) ? 1f : 0f);

                if (setting.TryCast<StringGameSetting>() is { } stringSetting)
                    return stringSetting.GetValueString(options.GetInt(stringSetting.OptionName));
            }
            catch (Exception)
            {
                // Option not used by the current mode.
            }

            return string.Empty;
        }

        private static string Fold(string text)
        {
            var builder = new StringBuilder(text.Length);
            foreach (var c in text.ToLowerInvariant())
            {
                if (Folded.TryGetValue(c, out var folded))
                {
                    builder.Append(folded);
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        private static Dictionary<char, string> BuildFolded()
        {
            var table = new Dictionary<char, string>();
            Add("àâäáãåā", "a");
            Add("çćč", "c");
            Add("éèêëēė", "e");
            Add("îïíìī", "i");
            Add("ñń", "n");
            Add("ôöóòõøō", "o");
            Add("ùûüúū", "u");
            Add("ÿý", "y");
            Add("ß", "ss");
            Add("æ", "ae");
            Add("œ", "oe");
            return table;

            void Add(string chars, string folded)
            {
                foreach (var c in chars)
                {
                    table[c] = folded;
                }
            }
        }
    }

    /// <summary>
    ///     Buttons added to the title bar of the role guide (Match Info), copied from the MiraAPI sort button:
    ///     - back: a left arrow (MiraAPI "previous page" sprites) on the left of the close button, on the role and modifier pages,
    ///       going back to the roles or modifiers list, hidden on any tab change;
    ///     - close: a cross in the top right corner of the window, always shown, closing the guide (like Escape).
    /// </summary>
    [HarmonyPatch]
    public static class BackButton
    {
        private static readonly FieldInfo WikiScrollerField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_wikiScroller");
        private static readonly FieldInfo OrderButtonField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_searchSortingOrderButton");
        private static readonly FieldInfo TitleTextField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_titleText");

        // Drawn over the wiki page (role descriptions use the guide sorting orders).
        private const int SortingOrder = 500;

        // Distance of the close button center from the outer corner of the window, in button sizes
        // (the top border of the window is thinner than its right one).
        private const float CornerOffsetX = 1.0f;
        private const float CornerOffsetY = 0.95f;

        // When the window is wider than the screen (4:3): distance of the close button center from the screen edge.
        private const float ScreenEdgeOffset = 0.57f;

        // Height of the close button (about the guide button of the HUD: 55 px of a 600 px high screen, 6 units).
        private const float CloseButtonSize = 0.55f;

        // Space between the back arrow and the close button, in button sizes.
        private const float BackButtonGap = 0.29f;

        // Measured on screenshots (800x600 and 1366x768): the drawn arrow is off its sprite bounds by this much,
        // in close button sizes (to the right and downwards).
        private const float BackButtonCorrectionX = 0.13f;
        private const float BackButtonCorrectionY = 0.07f;

        private static PassiveButton? _backButton;
        private static PassiveButton? _closeButton;
        private static bool _backToModifiers;

        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "DisplayAdvancedWiki", [typeof(MatchInfoGuide), typeof(RoleBehaviour)]);
            yield return AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "DisplayAdvancedWiki", [typeof(MatchInfoGuide), typeof(BaseModifier)]);
        }

        [HarmonyPostfix]
        public static void DisplayAdvancedWikiPostfix(MethodBase __originalMethod)
        {
            var wikiScroller = WikiScrollerField.GetValue(null) as Scroller;
            if (wikiScroller == null || !wikiScroller.gameObject.activeSelf)
            {
                // MiraAPI waits for the end of the opening animation: the page is shown by a later call.
                return;
            }

            _backToModifiers = __originalMethod.GetParameters()[1].ParameterType == typeof(BaseModifier);
            var title = TitleTextField.GetValue(null) as TextMeshPro;
            if (title == null) return;

            var parent = title.transform.parent;
            if (!_backButton || _backButton!.transform.parent != parent)
            {
                _backButton = CreateButton(
                    parent,
                    "BorGuideBackButton",
                    new Vector3(title.transform.position.x, title.transform.position.y, title.transform.position.z - 1f),
                    MiraAssets.PageLeftIdle.LoadAsset(),
                    MiraAssets.PageLeftHover.LoadAsset(),
                    GoBack);
            }

            if (_backButton)
                PlaceNextToCloseButton(_backButton!);

            if (_backButton)
                _backButton!.gameObject.SetActive(true);
        }

        /// <summary>
        ///     Any tab change (roles list, modifiers, settings, players) leaves the role page.
        ///     In its own class: HarmonyX does not allow TargetMethods with other annotated patches in the same class.
        /// </summary>
        [HarmonyPatch(typeof(MatchInfoGuide), nameof(MatchInfoGuide.SetActiveTab))]
        public static class SetActiveTabPatch
        {
            public static void Postfix()
            {
                if (_backButton)
                    _backButton!.gameObject.SetActive(false);
            }
        }

        /// <summary>
        ///     Close button, created once the opening animation of the guide is over (positions are wrong during it).
        /// </summary>
        [HarmonyPatch(typeof(MatchInfoGuide))]
        public static class CloseButtonPatch
        {
            private static float _openedAt;

            [HarmonyPatch(nameof(MatchInfoGuide.Open))]
            [HarmonyPostfix]
            public static void OpenPostfix()
            {
                _openedAt = Time.time;
            }

            [HarmonyPatch(nameof(MatchInfoGuide.Update))]
            [HarmonyPostfix]
            public static void UpdatePostfix(MatchInfoGuide __instance)
            {
                if (!__instance.MatchInfoParent.activeSelf || Time.time < _openedAt + __instance.transitionOpen.duration + 0.1f)
                    return;

                var title = TitleTextField.GetValue(null) as TextMeshPro;
                if (title == null || (_closeButton && _closeButton!.transform.parent == title.transform.parent)) return;

                // Top right corner of the window frame: the smallest sprite around both the title and the sort buttons
                // (the biggest one is the full screen shade).
                var orderButton = OrderButtonField.GetValue(null) as PassiveButton;
                var titlePosition = title.transform.position;
                var orderPosition = orderButton ? orderButton!.transform.position : titlePosition;
                var background = __instance.MatchInfoParent.GetComponentsInChildren<SpriteRenderer>(true)
                    .Where(x => x.sprite && Contains(x.bounds, titlePosition) && Contains(x.bounds, orderPosition))
                    .OrderBy(x => x.bounds.size.x * x.bounds.size.y)
                    .FirstOrDefault();
                if (!background)
                {
                    // Tried again on the next opening only.
                    Warning("[Guide] No window frame found for the close button");
                    _openedAt = float.MaxValue;
                    return;
                }

                _closeButton = CreateCloseButton(__instance, title, background!.bounds.max);
            }

            /// <summary>
            ///     A close button like the game settings one, at the size of the guide button of the HUD, in the top right corner of the
            ///     window, kept inside the screen (the window is wider than a 4:3 screen).
            /// </summary>
            private static PassiveButton CreateCloseButton(MatchInfoGuide guide, TextMeshPro title, Vector3 corner)
            {
                // Size of the guide button of the HUD, when it can be measured: in the first game, it can still be appearing
                // (scaled down) when the guide opens, and the cross was tiny.
                var size = CloseButtonSize;
                var hudButton = HudManager.Instance ? HudManager.Instance.MatchInfoButton : null;
                var hudSprite = hudButton ? hudButton!.GetComponentsInChildren<SpriteRenderer>().FirstOrDefault(x => x.enabled && x.sprite) : null;
                if (hudSprite && hudSprite!.bounds.size.y >= CloseButtonSize * 0.8f && hudSprite.bounds.size.y <= CloseButtonSize * 1.25f)
                    size = hudSprite.bounds.size.y;

                // Inside the window frame (about 0.4 button thick), in its top right corner.
                corner.x -= size * CornerOffsetX;
                corner.y -= size * CornerOffsetY;
                var camera = HudManager.Instance ? HudManager.Instance.UICamera : Camera.main;
                if (camera)
                {
                    var screenMax = camera!.ViewportToWorldPoint(new Vector3(1f, 1f, 0f));
                    corner.x = Mathf.Min(corner.x, screenMax.x - (size * ScreenEdgeOffset));
                }

                var gameObject = new GameObject("BorGuideCloseButton") { layer = title.gameObject.layer };
                gameObject.transform.SetParent(title.transform.parent, false);
                gameObject.transform.position = new Vector3(corner.x, corner.y, title.transform.position.z - 1f);

                var renderer = gameObject.AddComponent<SpriteRenderer>();
                var idle = Keep(BorAssets.CloseButton.LoadAsset());
                var hover = Keep(BorAssets.CloseButtonHover.LoadAsset());
                renderer.sprite = idle;
                renderer.sortingOrder = SortingOrder;
                gameObject.transform.localScale = Vector3.one;
                var scale = size / renderer.bounds.size.y;
                gameObject.transform.localScale = new Vector3(scale, scale, 1f);

                var collider = gameObject.AddComponent<BoxCollider2D>();
                collider.size = idle.bounds.size;

                var button = gameObject.AddComponent<PassiveButton>();
                button.Colliders = new Collider2D[] { collider };
                button.ClickSound = HudManager.Instance ? HudManager.Instance.MapButton.ClickSound : null;
                button.OnMouseOver = new UnityEngine.Events.UnityEvent();
                button.OnMouseOut = new UnityEngine.Events.UnityEvent();
                button.OnMouseOver.AddListener((Action)(() => renderer.sprite = hover));
                button.OnMouseOut.AddListener((Action)(() => renderer.sprite = idle));
                button.OnClick = new Button.ButtonClickedEvent();
                button.OnClick.AddListener((Action)(() => guide.Close()));
                return button;
            }

            // The game unloads the unused assets when the scene changes: the hover sprite (only used under the mouse) lost its
            // texture after the first game, and the cross disappeared under the mouse.
            private static Sprite Keep(Sprite sprite)
            {
                sprite.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                sprite.texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                return sprite;
            }

            private static bool Contains(Bounds bounds, Vector3 position)
            {
                return position.x >= bounds.min.x && position.x <= bounds.max.x && position.y >= bounds.min.y && position.y <= bounds.max.y;
            }
        }

        /// <summary>
        ///     On the left of the close button, centered on it. Positioned with all its drawn sprites
        ///     (the copied sort button draws its background square with another renderer than the arrow).
        /// </summary>
        private static void PlaceNextToCloseButton(PassiveButton button)
        {
            var close = _closeButton ? _closeButton!.GetComponent<SpriteRenderer>() : null;
            var arrow = button.inactiveSprites ? button.inactiveSprites.GetComponent<SpriteRenderer>() : null;
            if (!close || !arrow || arrow!.bounds.size.y <= 0f) return;

            button.transform.localScale *= close!.bounds.size.y / arrow.bounds.size.y;

            var drawn = button.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(x => x.enabled && x.gameObject.activeSelf && x.sprite)
                .Select(x => x.bounds)
                .ToList();
            if (drawn.Count == 0) return;

            var bounds = drawn[0];
            foreach (var other in drawn.Skip(1))
            {
                bounds.Encapsulate(other);
            }

            var closeBounds = close.bounds;
            var gap = closeBounds.size.y * BackButtonGap;
            button.transform.position += new Vector3(
                closeBounds.min.x - gap - bounds.max.x + (closeBounds.size.y * BackButtonCorrectionX),
                closeBounds.center.y - bounds.center.y - (closeBounds.size.y * BackButtonCorrectionY),
                0f);
            var position = button.transform.position;
            button.transform.position = new Vector3(position.x, position.y, close.transform.position.z);
        }

        /// <summary>
        ///     Gets the back arrow while it is shown (role or modifier page), else null.
        /// </summary>
        public static PassiveButton? Shown => _backButton && _backButton!.gameObject.activeInHierarchy ? _backButton : null;

        /// <summary>
        ///     Gets the close cross while it is shown, else null.
        /// </summary>
        public static PassiveButton? CloseShown => _closeButton && _closeButton!.gameObject.activeInHierarchy ? _closeButton : null;

        private static void GoBack()
        {
            if (_backToModifiers)
            {
                MiraAPI.Patches.RoleGuidePatches.OpenModifiersTab();
            }
            else
            {
                MiraAPI.Patches.RoleGuidePatches.OpenRolesTab();
            }
        }

        /// <summary>
        ///     Copy of the MiraAPI sort button, without its label, with other sprites and action.
        /// </summary>
        private static PassiveButton? CreateButton(Transform parent, string name, Vector3 position, Sprite idle, Sprite hover, Action onClick)
        {
            var orderButton = OrderButtonField.GetValue(null) as PassiveButton;
            if (orderButton == null) return null;

            var button = Object.Instantiate(orderButton, parent);
            button.name = name;
            button.gameObject.SetActive(true);
            button.transform.localScale = orderButton.transform.lossyScale.x > 0f
                ? orderButton.transform.lossyScale / parent.lossyScale.x
                : Vector3.one;
            button.transform.position = position;

            // The sort button only takes clicks inside the search bar mask, hidden on the wiki pages.
            button.ClickMask = null;
            foreach (var renderer in button.GetComponentsInChildren<SpriteRenderer>(true))
            {
                renderer.maskInteraction = SpriteMaskInteraction.None;
                renderer.sortingOrder = SortingOrder;
            }

            foreach (var text in button.GetComponentsInChildren<TextMeshPro>(true))
            {
                Object.Destroy(text.gameObject);
            }

            SetSprite(button.inactiveSprites.GetComponent<SpriteRenderer>(), idle);
            SetSprite(button.activeSprites.GetComponent<SpriteRenderer>(), hover);

            button.OnClick = new Button.ButtonClickedEvent();
            button.OnClick.AddListener(onClick);
            return button;
        }

        /// <summary>
        ///     Same size as the sort button sprite (as MiraAPI does for its "previous" / "next" page buttons).
        /// </summary>
        private static void SetSprite(SpriteRenderer renderer, Sprite sprite)
        {
            if (!renderer) return;

            var height = renderer.sprite ? renderer.sprite.bounds.size.y * renderer.transform.localScale.y : 0f;
            var scale = height > 0f && sprite.bounds.size.y > 0f ? height / sprite.bounds.size.y : 1f;
            renderer.sprite = sprite;
            renderer.transform.localScale = new Vector3(scale, scale, 1f);
        }
    }

    /// <summary>
    ///     Role guide (Match Info): MiraAPI always opens it on the roles list. It opens on the settings the first time,
    ///     then on the last page shown (tab, settings page, role or modifier page), for as long as the game runs.
    ///     Kept here and not in MiraAPI, which forgets everything when a new guide is created (each lobby and game).
    /// </summary>
    [HarmonyPatch]
    public static class LastPage
    {
        private static readonly FieldInfo SettingsPageField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_settingsPage");

        private const int PlayersTabIndex = 0;
        private const int SettingsTabIndex = 1;
        private const int ModifiersTabIndex = 3;

        private static int _lastTab = SettingsTabIndex;
        private static int _lastSettingsPage;
        private static RoleTypes? _lastRole;
        private static BaseModifier? _lastModifier;

        private const int RolesTabIndex = 2;

        // MiraAPI opens the roles tab itself in Open: not a choice of the player.
        private static bool _opening;

        /// <summary>
        ///     Opens the guide on the page of a role (a clickable term of the chat, <see cref="Modules.Chat.BorChatLinks"/>).
        /// </summary>
        public static void Show(RoleBehaviour role)
        {
            _lastTab = RolesTabIndex;
            _lastRole = role.Role;
            _lastModifier = null;
            OpenGuide();
        }

        /// <summary>
        ///     Opens the guide on the page of a modifier.
        /// </summary>
        public static void Show(BaseModifier modifier)
        {
            _lastTab = ModifiersTabIndex;
            _lastRole = null;
            _lastModifier = modifier;
            OpenGuide();
        }

        private static void OpenGuide()
        {
            Info($"[Guide] Opening the guide on {(_lastRole?.ToString() ?? _lastModifier?.ModifierName ?? "?")} (guide exists {(bool)MatchInfoGuide.Instance})");
            if (MatchInfoGuide.Instance)
                MatchInfoGuide.Instance.Open();
        }

        // Before the MiraAPI prefix (priority First): it returns false, which skips the prefixes after it.
        [HarmonyPatch(typeof(MatchInfoGuide), nameof(MatchInfoGuide.Open))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First + 100)]
        public static void OpenPrefix()
        {
            _opening = true;
        }

        [HarmonyPatch(typeof(MatchInfoGuide), nameof(MatchInfoGuide.Open))]
        [HarmonyPostfix]
        public static void OpenPostfix(MatchInfoGuide __instance)
        {
            try
            {
                if (__instance.MatchInfoParent.activeSelf && GameManager.Instance.TryCast<NormalGameManager>() != null)
                    Restore(__instance);
            }
            finally
            {
                _opening = false;
            }
        }

        private static void Restore(MatchInfoGuide guide)
        {
            Info($"[Guide] Guide opened: last tab {_lastTab}, settings page {_lastSettingsPage}, role {_lastRole?.ToString() ?? "none"}, modifier {_lastModifier?.ModifierName ?? "none"}");
            SettingsPageField.SetValue(null, _lastSettingsPage);

            switch (_lastTab)
            {
                case ModifiersTabIndex:
                    MiraAPI.Patches.RoleGuidePatches.OpenModifiersTab();
                    break;
                case PlayersTabIndex:
                case SettingsTabIndex:
                    guide.SetActiveTab(_lastTab);
                    break;
            }

            // MiraAPI shows the page once the opening animation is over.
            if (_lastModifier != null)
            {
                MiraAPI.Patches.RoleGuidePatches.DisplayAdvancedWiki(guide, _lastModifier);
            }
            else if (_lastRole is { } roleType &&
                     CustomRoleManager.AllStoredRoleBehaviours.FirstOrDefault(role => role && role.Role == roleType) is { } role)
            {
                MiraAPI.Patches.RoleGuidePatches.DisplayAdvancedWiki(guide, role);
            }
        }

        /// <summary>
        ///     Any tab change leaves the role or modifier page.
        /// </summary>
        [HarmonyPatch(typeof(MatchInfoGuide), nameof(MatchInfoGuide.SetActiveTab))]
        [HarmonyPostfix]
        public static void SetActiveTabPostfix(int tabIndex)
        {
            if (_opening) return;

            Info($"[Guide] Tab {tabIndex} chosen");
            _lastTab = tabIndex;
            _lastRole = null;
            _lastModifier = null;
        }

        [HarmonyPatch(typeof(MiraAPI.Patches.RoleGuidePatches), "ChangeSettingsPage")]
        [HarmonyPostfix]
        public static void ChangeSettingsPagePostfix()
        {
            _lastSettingsPage = (int)SettingsPageField.GetValue(null)!;
        }

        [HarmonyPatch(typeof(MiraAPI.Patches.RoleGuidePatches), nameof(MiraAPI.Patches.RoleGuidePatches.DisplayAdvancedWiki), typeof(MatchInfoGuide), typeof(RoleBehaviour))]
        [HarmonyPostfix]
        public static void DisplayRoleWikiPostfix(RoleBehaviour role)
        {
            _lastRole = role.Role;
            _lastModifier = null;
            Info($"[Guide] Role page shown: {role.NiceName} ({role.Role})");
        }

        [HarmonyPatch(typeof(MiraAPI.Patches.RoleGuidePatches), nameof(MiraAPI.Patches.RoleGuidePatches.DisplayAdvancedWiki), typeof(MatchInfoGuide), typeof(BaseModifier))]
        [HarmonyPostfix]
        public static void DisplayModifierWikiPostfix(BaseModifier modifier)
        {
            _lastModifier = modifier;
            _lastRole = null;
            Info($"[Guide] Modifier page shown: {modifier.ModifierName}");
        }
    }

    /// <summary>
    ///     A client could open the role guide over the game settings view of the lobby (LobbyViewSettingsPane): both
    ///     were drawn mixed together, and the mouse wheel scrolled the settings. The settings view is closed first.
    /// </summary>
    [HarmonyPatch(typeof(MatchInfoGuide), nameof(MatchInfoGuide.Open))]
    public static class OverSettings
    {
        // Before the MiraAPI prefix (priority First): it returns false, which skips the prefixes after it.
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First + 100)]
        public static void OpenPrefix()
        {
            if (!GameStartManager.InstanceExists || !GameStartManager.Instance.LobbyInfoPane) return;

            var settingsView = GameStartManager.Instance.LobbyInfoPane.LobbyViewSettingsPane;
            // Its back button, as the player would close it.
            if (settingsView && settingsView.gameObject.activeSelf && settingsView.backButton)
                Info("[Guide] Lobby settings view closed before opening the guide");
            if (settingsView && settingsView.gameObject.activeSelf && settingsView.backButton)
                settingsView.backButton.OnClick.Invoke();
        }
    }

    /// <summary>
    ///     Gamepad navigation in the guide. The game only gives the tabs and the players to the navigation: the buttons
    ///     shown in the window (search, sort, role and modifier banners, settings pages, back arrow, close cross, of
    ///     MiraAPI and of BOR) are given to it too, the list following the page shown; the 4 tabs at the bottom are left
    ///     to LT / RT. A list of the guide scrolls to the selected button. B closes the guide (icon on the cross), Y goes
    ///     back from a role page (<see cref="global::BetterOtherRoles.Keybinds.BorKeybinds.GuideBack"/>, icon on the arrow), LB / RB change the
    ///     settings page, the button shown on the search icon selects the search bar; the other buttons copied by MiraAPI
    ///     from the HUD settings button lose its icon. The LT / RT icons go on both sides of the tabs.
    /// </summary>
    [HarmonyPatch(typeof(MatchInfoGuide), nameof(MatchInfoGuide.Update))]
    public static class GamepadNavigation
    {
        private const string MenuName = "MatchInfoGuide";
        private const string GlyphName = "BorGuideGlyph";

        // The buttons are looked for again this often (pages and lists change without a single event for it).
        private const float RefreshInterval = 0.5f;

        // Space kept between a selected button and the edge of its list when it scrolls to it.
        private const float ScrollMargin = 0.15f;

        // Two banners further apart than this sideways are in two columns; closer than this up or down, on the same row.
        private const float ColumnTolerance = 1f;
        private const float RowTolerance = 0.7f;
        private static int _linkedBanners = -1; // Development Debug Log

        // Wider than this: a background or a shade over the whole window, not a button.
        private const float MaxButtonWidth = 6f;

        // Height of the B and Y icons, in heights of their button; gap of the LT / RT icons from the tabs.
        private const float GlyphHeight = 0.45f;
        private const float TabGlyphGap = 0.1f;

        // LB / RB inside Prev / Next: a bit smaller.
        private const float InsideGlyphScale = 0.8f;

        private static readonly FieldInfo SearchBoxField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_searchBoxTmp");
        private static readonly FieldInfo TabContainerField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "tabButtonContainer");
        private static readonly FieldInfo TabBackgroundField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "tabContainerRend");
        private static readonly PropertyInfo SettingsTabActiveProperty = AccessTools.Property(typeof(MiraAPI.Patches.RoleGuidePatches), "IsSettingsTabActive");
        private static readonly MethodInfo ChangeSettingsPageMethod = AccessTools.Method(typeof(MiraAPI.Patches.RoleGuidePatches), "ChangeSettingsPage");
        private static readonly FieldInfo RolesListField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_rolesScroller");
        private static readonly FieldInfo ModifiersListField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_modifiersScroller");
        private static readonly FieldInfo PrevButtonField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_searchSortingFilterButton");
        private static readonly FieldInfo NextButtonField = AccessTools.Field(typeof(MiraAPI.Patches.RoleGuidePatches), "_searchSortingGroupButton");

        // Selected role banner (gamepad): the color of its name and the size of its icon, given back when deselected.
        private static readonly Color SelectedNameColor = new(0.3f, 0.85f, 1f);
        private const float SelectedIconScale = 1.2f;
        private static MatchInfoRolePanel? _highlighted;
        private static Color _highlightedColor;
        private static Vector3 _highlightedScale;

        private static float _nextRefresh;
        private static UiElement? _lastSelection;
        private static int _searchAction = -1;
        private static string _lastList = string.Empty; // Development Debug Log

        public static void Postfix(MatchInfoGuide __instance)
        {
            if (!__instance.MatchInfoParent.activeSelf || !ControllerManager.Instance) return;

            var state = ControllerManager.Instance.CurrentUiState;
            if (state == null || state.MenuName != MenuName) return;

            // B: the close button of the game, always.
            state.BackButton = __instance.closeButton;

            var refresh = Time.unscaledTime >= _nextRefresh;
            if (refresh)
            {
                _nextRefresh = Time.unscaledTime + RefreshInterval;
                FitListEnds();
            }

            // Back (Y, Backspace): with the controller or the keyboard (not while typing a search, BorPadKeys).
            var back = BackButton.Shown;
            if (back && global::BetterOtherRoles.Keybinds.BorPadKeys.GetButtonDown(global::BetterOtherRoles.Keybinds.BorKeybinds.GuideBack))
            {
                Info("[GuidePad] Back key: back to the list"); // Development Debug Log
                back!.OnClick.Invoke();
            }

            // With the mouse or the keyboard, nothing more to do (the list of the buttons is long with the role banners).
            if (ActiveInputManager.currentControlType != ActiveInputManager.InputType.Joystick) return;

            if (refresh)
                Refresh(__instance, state);

            // Each frame: the window moves and grows during the opening animation.
            PlaceTabGlyphs(__instance);
            foreach (var (button, inside) in Glyphs.Values.ToList())
            {
                if (button && button.gameObject.activeInHierarchy)
                    PlaceGlyph(button, inside);
            }

            HandleButtons(state);
            FollowSelection(state);
        }

        // LB / RB settings pages, the button of the search icon on the search bar.
        private static void HandleButtons(ControllerUiElementsState state)
        {
            var player = ReInput.players.GetPlayer(0);
            if ((bool)SettingsTabActiveProperty.GetValue(null)!)
            {
                if (player.GetButtonDown((int)RewiredConstsEnum.Action.MenuLB))
                    ChangeSettingsPageMethod.Invoke(null, [-1]);
                else if (player.GetButtonDown((int)RewiredConstsEnum.Action.MenuRB))
                    ChangeSettingsPageMethod.Invoke(null, [1]);
            }

            if (_searchAction >= 0 && player.GetButtonDown(_searchAction) && SearchBoxField.GetValue(null) is TextBoxTMP search)
            {
                Info($"[GuidePad] Search icon button ({_searchAction}): search bar selected"); // Development Debug Log
                if (search) search.GiveFocus();
            }

            foreach (var (action, direction) in DpadActions) // Development Debug Log
            {
                if (player.GetButtonDown(action))
                    Info($"[GuidePad] D-pad {direction}: selection {(state.CurrentSelection ? state.CurrentSelection.name : "none")}, {state.SelectableUiElements.Count} buttons, UI controller active {ControllerManager.Instance.IsUiControllerActive}");
            }
        }

        // Development Debug Log: the D-pad actions of the menus, to see what the navigation gets.
        private static readonly (int Action, string Direction)[] DpadActions =
        [
            ((int)RewiredConstsEnum.Action.MenuUp, "up"),
            ((int)RewiredConstsEnum.Action.MenuDown, "down"),
            ((int)RewiredConstsEnum.Action.MenuLeft, "left"),
            ((int)RewiredConstsEnum.Action.MenuRight, "right"),
        ];

        // The buttons shown in the window, given to the navigation; those gone or hidden are taken out. The icons follow.
        private static void Refresh(MatchInfoGuide guide, ControllerUiElementsState state)
        {
            var tabs = (TabContainerField.GetValue(null) as Component)?.transform;
            var shown = guide.MatchInfoParent.GetComponentsInChildren<PassiveUiElement>(false)
                .Where(x => IsButton(x) && (!tabs || !x.transform.IsChildOf(tabs)))
                .Cast<UiElement>()
                .ToList();

            // Compared by pointer, once each: the role banners make long lists (Contains on the game's list is slow).
            var shownIds = shown.Select(x => x.Pointer).ToHashSet();
            var current = state.SelectableUiElements.ToArray();
            var currentIds = current.Where(x => x).Select(x => x.Pointer).ToHashSet();
            var changed = current.Any(x => !x || !shownIds.Contains(x.Pointer)) || shown.Any(x => !currentIds.Contains(x.Pointer));
            if (changed)
            {
                state.SelectableUiElements.Clear();
                foreach (var element in shown)
                    state.SelectableUiElements.Add(element);
                if (state.CurrentSelection && !shownIds.Contains(state.CurrentSelection!.Pointer))
                    state.CurrentSelection = null;

                var list = string.Join(", ", shown.Select(x => x.name).Distinct()); // Development Debug Log
                if (list != _lastList) // Development Debug Log
                    Info($"[GuidePad] {shown.Count} buttons in the navigation: {list}");
                _lastList = list; // Development Debug Log

                // The icons only change with the page (its buttons).
                UpdateGlyphs(guide);
            }

            // Each time: the banners move with the search, the filter, the grouping and the order.
            LinkBanners(shown);

            // The selection gone with its page: the highest button, with the gamepad only (the mouse shows no selection).
            if ((!state.CurrentSelection || !state.CurrentSelection!.isActiveAndEnabled) && shown.Count > 0 &&
                ActiveInputManager.currentControlType == ActiveInputManager.InputType.Joystick)
                ControllerManager.Instance.PickTopSelectable();
        }

        /// <summary>
        ///     Up in a column of role banners went to the search bar before the banner above: the game takes the nearest
        ///     button that way, and the banner above is hidden above the list, further. Each banner is linked to the
        ///     banners around it in its list (explicit navigation of the game); those of the top row keep the automatic
        ///     navigation, to go up to the search bar and the buttons.
        /// </summary>
        private static void LinkBanners(List<UiElement> shown)
        {
            var banners = shown
                .Where(x => x.GetComponentInParent<MatchInfoRolePanel>())
                .Select(x => (Element: x, Position: Center(x), List: x.GetComponentInParent<Scroller>()))
                .Where(x => x.List)
                .ToList();

            var linked = 0;
            foreach (var (element, position, list) in banners)
            {
                var others = banners.Where(x => x.Element.Pointer != element.Pointer && x.List!.Pointer == list!.Pointer).ToList();
                var up = Nearest(others.Where(x => Mathf.Abs(x.Position.x - position.x) < ColumnTolerance && x.Position.y > position.y), position);
                var navigation = element.ControllerNav;
                if (!up)
                {
                    navigation.mode = ControllerNavigation.Mode.Automatic;
                    element.ControllerNav = navigation;
                    continue;
                }

                navigation.mode = ControllerNavigation.Mode.Explicit;
                navigation.selectOnUp = up;
                navigation.selectOnDown = Nearest(others.Where(x => Mathf.Abs(x.Position.x - position.x) < ColumnTolerance && x.Position.y < position.y), position);
                navigation.selectOnLeft = Nearest(others.Where(x => x.Position.x < position.x - ColumnTolerance && Mathf.Abs(x.Position.y - position.y) < RowTolerance), position);
                navigation.selectOnRight = Nearest(others.Where(x => x.Position.x > position.x + ColumnTolerance && Mathf.Abs(x.Position.y - position.y) < RowTolerance), position);
                element.ControllerNav = navigation;
                linked++;
            }

            if (linked != _linkedBanners) // Development Debug Log
                Info($"[GuidePad] {linked} banners linked to the banners around them, {banners.Count - linked} on the top row");
            _linkedBanners = linked; // Development Debug Log
        }

        // Where the game measures from: the center of the collider of the button.
        private static Vector2 Center(UiElement element)
        {
            var collider = element.GetComponent<Collider2D>();
            return collider ? collider!.bounds.center : element.transform.position;
        }

        private static UiElement? Nearest<T>(IEnumerable<(UiElement Element, Vector2 Position, T List)> candidates, Vector2 position)
        {
            return candidates.OrderBy(x => (x.Position - position).sqrMagnitude).Select(x => x.Element).FirstOrDefault();
        }

        // The icon of the HUD settings button (copied by MiraAPI) kept on the search icon only, whose button selects the
        // search bar; B on the cross, Y on the back arrow, LT / RT on both sides of the tabs.
        private static void UpdateGlyphs(MatchInfoGuide guide)
        {
            foreach (var glyph in guide.MatchInfoParent.GetComponentsInChildren<ActionMapGlyphDisplay>(false))
            {
                if (!glyph || glyph.name == GlyphName) continue;
                if (guide.glyphL && glyph.gameObject == guide.glyphL.gameObject) continue;
                if (guide.glyphR && glyph.gameObject == guide.glyphR.gameObject) continue;

                if (IsUnder(glyph.transform, "SearchIconButton"))
                {
                    _searchAction = (int)glyph.actionToDisplayMappedGlyphFor;
                    continue;
                }

                Info($"[GuidePad] Icon {glyph.name} of {glyph.transform.parent?.name} removed (action {glyph.actionToDisplayMappedGlyphFor})"); // Development Debug Log
                glyph.gameObject.SetActive(false);
                Object.Destroy(glyph);
            }

            var close = BackButton.CloseShown;
            if (close)
                AddGlyph(close!, (int)RewiredConstsEnum.Action.MenuCancel);
            var back = BackButton.Shown;
            var backAction = global::BetterOtherRoles.Keybinds.BorKeybinds.GuideBack.RewiredInputAction;
            if (back && backAction != null)
                AddGlyph(back!, backAction.id);

            // LB / RB on Prev / Next of the settings pages (the filter and group buttons of MiraAPI there).
            var settings = (bool)SettingsTabActiveProperty.GetValue(null)!;
            SetPageGlyph(PrevButtonField.GetValue(null) as PassiveButton, settings, (int)RewiredConstsEnum.Action.MenuLB);
            SetPageGlyph(NextButtonField.GetValue(null) as PassiveButton, settings, (int)RewiredConstsEnum.Action.MenuRB);
        }

        private static void SetPageGlyph(PassiveButton? button, bool shown, int action)
        {
            if (!button) return;

            if (shown)
            {
                // Inside the button: below it, the list hides the icon.
                AddGlyph(button!, action, true);
                return;
            }

            var glyph = button!.transform.Find(GlyphName);
            if (glyph) Object.Destroy(glyph.gameObject);
        }

        private static bool IsUnder(Transform transform, string name)
        {
            for (var current = transform; current; current = current.parent)
            {
                if (current.name == name) return true;
            }

            return false;
        }

        // An icon of the button of an action in the bottom left corner of a button, shown with a gamepad only (the game's
        // ActionMapGlyphDisplay), its size following the button.
        // The icons added, by button: placed again each frame (the window grows during its opening animation).
        private static readonly Dictionary<IntPtr, (PassiveButton Button, bool Inside)> Glyphs = [];

        private static void AddGlyph(PassiveButton button, int action, bool inside = false)
        {
            if (!button.transform.Find(GlyphName))
            {
                var gameObject = new GameObject(GlyphName) { layer = button.gameObject.layer };
                gameObject.transform.SetParent(button.transform, false);

                // Not seen before its first placement (its size comes from the button).
                gameObject.transform.localScale = Vector3.zero;
                gameObject.AddComponent<SpriteRenderer>();
                var display = gameObject.AddComponent<ActionMapGlyphDisplay>();
                display.actionToDisplayMappedGlyphFor = (RewiredConstsEnum.Action)action;
                display.UpdateGlyphDisplay();
                Info($"[GuidePad] Icon of action {action} added on {button.name}"); // Development Debug Log
            }

            Glyphs[button.Pointer] = (button, inside);
            PlaceGlyph(button, inside);
        }

        // In the bottom left corner of the button (inside it: LB / RB, smaller, the list hides what is below).
        private static void PlaceGlyph(PassiveButton button, bool inside)
        {
            var child = button.transform.Find(GlyphName);
            var renderer = child ? child.GetComponent<SpriteRenderer>() : null;
            var main = button.GetComponentsInChildren<SpriteRenderer>(false)
                .Where(x => x != renderer && x.enabled && x.sprite)
                .OrderByDescending(x => x.bounds.size.x * x.bounds.size.y)
                .FirstOrDefault();
            if (!renderer || !renderer!.sprite || !main) return;

            renderer.sortingLayerID = main!.sortingLayerID;
            renderer.sortingOrder = main.sortingOrder + 2;
            var size = renderer.sprite.bounds.size.y;
            var parentScale = renderer.transform.parent.lossyScale.y;
            if (size <= 0f || parentScale <= 0f) return;

            var bounds = main.bounds;
            var height = bounds.size.y * GlyphHeight * (inside ? InsideGlyphScale : 1f);
            renderer.transform.localScale = Vector3.one * (height / (size * parentScale));
            var y = inside ? bounds.min.y + (height / 2f) : bounds.min.y;
            renderer.transform.position = new Vector3(bounds.min.x, y, main.transform.position.z - 0.1f);
        }

        // The LT / RT icons of the tab change, on the left and the right of the bar of the 4 tabs.
        private static void PlaceTabGlyphs(MatchInfoGuide guide)
        {
            if (TabBackgroundField.GetValue(null) is not SpriteRenderer bar || !bar) return;

            var bounds = bar.bounds;
            Place(guide.glyphL, bounds.min.x, -1f);
            Place(guide.glyphR, bounds.max.x, 1f);

            void Place(SpriteRenderer glyph, float edge, float side)
            {
                if (!glyph) return;

                var half = glyph.bounds.extents.x > 0f ? glyph.bounds.extents.x : 0.25f;
                var position = glyph.transform.position;
                glyph.transform.position = new Vector3(edge + (side * (half + TabGlyphGap)), bounds.center.y, position.z);
            }
        }

        /// <summary>
        ///     The task list (and the tab of the role, the same panel) does not open under the guide: its gamepad button
        ///     stays on while the guide is open.
        /// </summary>
        [HarmonyPatch(typeof(TaskPanelBehaviour), nameof(TaskPanelBehaviour.ToggleOpen))]
        public static class TaskPanelUnderGuide
        {
            public static bool Prefix()
            {
                var open = MatchInfoGuide.Instance && MatchInfoGuide.Instance.IsActive;
                if (open) Info("[GuidePad] Task list toggle refused: the guide is open"); // Development Debug Log
                return !open;
            }
        }

        // A button that can be clicked: active, with a collider on, not a list or its scrollbar, not a background.
        private static bool IsButton(PassiveUiElement element)
        {
            if (!element || !element.isActiveAndEnabled) return false;
            if (element.TryCast<Scroller>() != null || element.TryCast<Scrollbar>() != null) return false;

            var collider = element.Colliders?.FirstOrDefault(x => x && x.enabled) ?? element.GetComponent<Collider2D>();
            return collider && collider!.enabled && collider.bounds.size.x <= MaxButtonWidth;
        }

        // A new selection in a list of the guide, not wholly seen: the list scrolls to put it at the top.
        private static void FollowSelection(ControllerUiElementsState state)
        {
            var selection = state.CurrentSelection;
            if (selection == _lastSelection) return;

            _lastSelection = selection;
            Highlight(selection ? selection!.GetComponentInParent<MatchInfoRolePanel>() : null);
            if (!selection) return;

            var scroller = selection!.GetComponentInParent<Scroller>();
            if (!scroller || !scroller.Inner || !selection.transform.IsChildOf(scroller.Inner)) return;

            ScrollTo(scroller, selection);
        }

        // The role banner selected with the gamepad: its name colored and its icon bigger (MiraAPI only fades the icon a
        // little on hover); the previous one back as it was.
        private static void Highlight(MatchInfoRolePanel? panel)
        {
            if (_highlighted == panel) return;

            if (_highlighted)
            {
                if (_highlighted!.roleName) _highlighted.roleName.color = _highlightedColor;
                if (_highlighted.roleIcon) _highlighted.roleIcon.transform.localScale = _highlightedScale;
            }

            _highlighted = panel;
            if (!panel) return;

            if (panel!.roleName)
            {
                _highlightedColor = panel.roleName.color;
                panel.roleName.color = SelectedNameColor;
            }

            if (panel.roleIcon)
            {
                _highlightedScale = panel.roleIcon.transform.localScale;
                panel.roleIcon.transform.localScale = _highlightedScale * SelectedIconScale;
            }
        }

        // The part of a list seen on screen: its mask (the hitbox of the scroller is only a strip at the bottom), without
        // the bottom covered by the bar of the tabs.
        private static Bounds View(Scroller scroller)
        {
            var parent = scroller.transform.parent ? scroller.transform.parent : scroller.transform;
            var mask = parent.GetComponentsInChildren<SpriteMask>(false).FirstOrDefault(x => x.enabled);
            Bounds view;
            if (mask)
                view = mask!.bounds;
            else if (scroller.Hitbox)
                view = scroller.Hitbox.bounds;
            else
                return default;

            if (TabBackgroundField.GetValue(null) is SpriteRenderer tabs && tabs && tabs.isVisible)
            {
                var top = tabs.bounds.max.y;
                if (top > view.min.y && top < view.max.y)
                    view.SetMinMax(new Vector3(view.min.x, top, view.min.z), view.max);
            }

            return view;
        }

        // The bounds of a button to show: its whole role banner when it is one (the icon only takes the clicks).
        private static (float Bottom, float Top) Extent(UiElement selection)
        {
            var panel = selection.GetComponentInParent<MatchInfoRolePanel>();
            var renderers = panel
                ? panel!.GetComponentsInChildren<SpriteRenderer>(false).Where(x => x.enabled && x.sprite).Select(x => x.bounds).ToList()
                : [];
            if (renderers.Count > 0) return (renderers.Min(x => x.min.y), renderers.Max(x => x.max.y));

            var collider = selection.GetComponent<Collider2D>();
            return collider
                ? (collider!.bounds.min.y, collider.bounds.max.y)
                : (selection.transform.position.y, selection.transform.position.y);
        }

        /// <summary>
        ///     The roles and modifiers lists of MiraAPI can scroll far past their last banner (mouse wheel too): their end
        ///     is set to the last row of banners shown at the top of the list.
        /// </summary>
        private static void FitListEnds()
        {
            foreach (var field in new[] { RolesListField, ModifiersListField })
            {
                if (field.GetValue(null) is not Scroller scroller || !scroller || !scroller.isActiveAndEnabled || !scroller.Inner) continue;

                // The last row can come up to the place of the first row, as a row selected with the gamepad.
                var banners = scroller.Inner.GetComponentsInChildren<MatchInfoRolePanel>(false);
                if (banners.Length == 0 || scroller.Inner.lossyScale.y <= 0f) continue;

                var bounds = scroller.GetYBounds();
                var end = Mathf.Max(bounds.min, TopPlace(scroller, banners.Min(x => x.transform.position.y), banners.Max(x => x.transform.position.y)));
                if (Mathf.Abs(bounds.max - end) < 0.01f) continue;

                Info($"[GuidePad] End of {scroller.name}: {bounds.max:0.##} -> {end:0.##}"); // Development Debug Log
                scroller.SetYBoundsMax(end);
                if (scroller.Inner.localPosition.y > end)
                    scroller.ScrollPercentY(1f);
            }
        }

        /// <summary>
        ///     Place of a list (local y of its contents) putting a row of banners where the first row is when the list is
        ///     at its start. From the places of the banners: the pictures of a banner do not give its height well.
        /// </summary>
        private static float TopPlace(Scroller scroller, float rowY, float firstRowY)
        {
            return scroller.GetYBounds().min + ((firstRowY - rowY) / scroller.Inner.lossyScale.y);
        }

        private static void ScrollTo(Scroller scroller, UiElement selection)
        {
            var bounds = scroller.GetYBounds();
            var view = View(scroller);
            if (bounds.Width < 0.0001f || view.size.y <= 0f) return;

            var (bottom, top) = Extent(selection);

            // Not wholly seen: the list scrolls to put it at the top (up to the end of the list). Moving the content up
            // (its local y up) shows what is below.
            if (top <= view.max.y - ScrollMargin && bottom >= view.min.y + ScrollMargin) return;

            var scale = scroller.Inner.lossyScale.y;
            if (scale <= 0f) return;

            // A role banner: at the place of the first row; another button: its top at the top of the list.
            var before = scroller.Inner.localPosition.y;
            var panel = selection.GetComponentInParent<MatchInfoRolePanel>();
            var wanted = before - ((top - (view.max.y - ScrollMargin)) / scale);
            if (panel)
            {
                var firstRow = scroller.Inner.GetComponentsInChildren<MatchInfoRolePanel>(false).Max(x => x.transform.position.y);
                wanted = TopPlace(scroller, panel!.transform.position.y, firstRow);
            }

            var target = Mathf.Clamp(wanted, bounds.min, bounds.max);
            if (Mathf.Approximately(target, before)) return;

            scroller.ScrollPercentY(bounds.ReverseLerp(target));
            Info($"[GuidePad] {selection.name} selected: list {scroller.name} from {before:0.##} to {target:0.##} (wanted {wanted:0.##}), " +
                 $"bounds {bounds.min:0.##}-{bounds.max:0.##}, view {view.min.y:0.##}-{view.max.y:0.##}, button {bottom:0.##}-{top:0.##}, scale {scale:0.##}, now {scroller.Inner.localPosition.y:0.##}"); // Development Debug Log
        }
    }
}
