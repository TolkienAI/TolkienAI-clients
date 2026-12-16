package ai.tolkien.client

/**
 * Every place the app can be. Four are tab roots ([Bots], [Chat], [Teams], [AppSettings]); the rest are
 * pushed on top of a tab. Note [Settings] is ONE BOT's settings (13 sections); [AppSettings] is the app's own.
 */
enum class Screen {
    // tab roots
    Bots, Chat, Teams, AppSettings,
    // pushed screens
    Search, Chief, Bot, Thread, TeamMap, WorkBoard, History, Status, Settings, Alerts, Connectors, Commands, Library, Routines, Templates, Rooms,
}

/** The four bottom tabs, always visible once paired. */
enum class Tab(val label: String, val root: Screen) {
    Bots("Bots", Screen.Bots),
    Chat("Chat", Screen.Chat),
    Teams("Teams", Screen.Teams),
    Settings("Settings", Screen.AppSettings);

    companion object {
        /** The tab the app opens on, and the one Back walks to before it would leave the app. */
        val HOME = Chat
    }
}

/** One place on a tab's back stack. [botId] / [threadId] say which bot or thread a Bot, Thread or Settings place is about. */
data class Dest(val screen: Screen, val botId: String? = null, val threadId: String? = null)

/**
 * Where the owner is: the selected tab and each tab's own back stack. Immutable; every move makes a new one.
 * Plain Kotlin with no Android in it, so the rules are unit-tested off-device.
 *
 *  - Each tab keeps its own stack: leave a tab and come back, and you are where you were.
 *  - Tapping the tab you are already on goes back to its root.
 *  - Back walks out one level at a time, then (from a tab's root) to the home tab, and only from the home
 *    tab's root does it return null — the one case where the activity may let the app close.
 */
data class NavState(
    val tab: Tab = Tab.HOME,
    val stacks: Map<Tab, List<Dest>> = Tab.entries.associateWith { listOf(Dest(it.root)) },
) {
    val stack: List<Dest> get() = stacks.getValue(tab)
    val current: Dest get() = stack.last()
    val screen: Screen get() = current.screen
    val atRoot: Boolean get() = stack.size == 1
    /** False only on the home tab's root: there, Back would leave the app. */
    val canGoBack: Boolean get() = !(tab == Tab.HOME && atRoot)

    /** A tab tapped in the bar. The same tab again returns to its root. */
    fun select(to: Tab): NavState =
        if (to == tab) copy(stacks = stacks + (to to listOf(Dest(to.root)))) else copy(tab = to)

    /** Open [d] on the current tab. Opening what is already on top does nothing. */
    fun push(d: Dest): NavState = if (current == d) this else copy(stacks = stacks + (tab to stack + d))

    /** The place on top is now [d] (a new thread that got its real id, settings of another bot). */
    fun replaceTop(d: Dest): NavState = copy(stacks = stacks + (tab to stack.dropLast(1) + d))

    /** Switch to [to] with [path] stacked on its root (the chief's chat, from anywhere). */
    fun show(to: Tab, vararg path: Dest): NavState = copy(tab = to, stacks = stacks + (to to listOf(Dest(to.root)) + path))

    /** Back one step, or null when there is nowhere left to go but out of the app. */
    fun back(): NavState? = when {
        !atRoot -> copy(stacks = stacks + (tab to stack.dropLast(1)))
        tab != Tab.HOME -> copy(tab = Tab.HOME)
        else -> null
    }
}
