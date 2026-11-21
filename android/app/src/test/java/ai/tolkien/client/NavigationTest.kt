package ai.tolkien.client

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertSame
import kotlin.test.assertTrue

/** The bottom-tab navigation rules: four tabs, a back stack each, and Back that never leaves the app by accident. */
class NavigationTest {
    private val wren = Dest(Screen.Bot, "wren")
    private val wrenThread = Dest(Screen.Thread, "wren", "thr-1")

    @Test fun fourTabsInOrderEachWithItsOwnRoot() {
        assertEquals(listOf("Bots", "Chat", "Teams", "Settings"), Tab.entries.map { it.label })
        assertEquals(listOf(Screen.Bots, Screen.Chat, Screen.Teams, Screen.AppSettings), Tab.entries.map { it.root })
    }

    @Test fun opensOnTheChatTabAtItsRoot() {
        val n = NavState()
        assertEquals(Tab.Chat, n.tab); assertEquals(Screen.Chat, n.screen); assertTrue(n.atRoot)
    }

    @Test fun everyDrawerItemHasATabToLiveIn() {
        // The drawer is gone: inbox -> Chat, team map / history -> Teams, commands / library / routines / status -> Settings,
        // templates -> Bots. Each is pushed on the tab it belongs to and Back returns to that tab's root.
        val homes = mapOf(
            Screen.Chat to Tab.Chat, Screen.TeamMap to Tab.Teams, Screen.History to Tab.Teams, Screen.Commands to Tab.Settings,
            Screen.Library to Tab.Settings, Screen.Routines to Tab.Settings, Screen.Status to Tab.Settings, Screen.Alerts to Tab.Settings,
            Screen.Templates to Tab.Bots,
        )
        for ((screen, tab) in homes) {
            val n = NavState().select(tab).let { if (screen == tab.root) it else it.push(Dest(screen)) }
            assertEquals(tab, n.tab); assertEquals(screen, n.screen)
            assertEquals(tab.root, (if (n.atRoot) n else n.back()!!).screen)
        }
    }

    @Test fun selectingAnotherTabKeepsTheFirstTabsStack() {
        var n = NavState().select(Tab.Bots).push(wren).push(wrenThread)
        n = n.select(Tab.Teams)
        assertEquals(Screen.Teams, n.screen)
        n = n.select(Tab.Bots)
        assertEquals(listOf(Dest(Screen.Bots), wren, wrenThread), n.stack)   // exactly where we left it
    }

    @Test fun eachTabHasItsOwnStack() {
        val n = NavState().select(Tab.Bots).push(wren).select(Tab.Teams).push(Dest(Screen.TeamMap))
        assertEquals(listOf(Dest(Screen.Teams), Dest(Screen.TeamMap)), n.stack)
        assertEquals(listOf(Dest(Screen.Bots), wren), n.stacks.getValue(Tab.Bots))
    }

    @Test fun tappingTheCurrentTabAgainGoesBackToItsRoot() {
        val n = NavState().select(Tab.Bots).push(wren).push(wrenThread).select(Tab.Bots)
        assertEquals(listOf(Dest(Screen.Bots)), n.stack); assertTrue(n.atRoot)
    }

    @Test fun backWalksOutOneLevelAtATime() {
        var n = NavState().select(Tab.Bots).push(wren).push(wrenThread)
        n = n.back()!!; assertEquals(Screen.Bot, n.screen)
        n = n.back()!!; assertEquals(Screen.Bots, n.screen); assertTrue(n.atRoot)
    }

    @Test fun backFromAnotherTabsRootGoesToTheHomeTabNotOutOfTheApp() {
        val n = NavState().select(Tab.Teams)
        assertTrue(n.canGoBack)
        val home = n.back()
        assertNotNull(home)
        assertEquals(Tab.Chat, home.tab); assertEquals(Screen.Chat, home.screen)
    }

    @Test fun backOnlyLeavesTheAppFromTheHomeTabsRoot() {
        val n = NavState()
        assertFalse(n.canGoBack)
        assertNull(n.back())
        // ...but not from a pushed screen on the home tab
        val deep = n.push(Dest(Screen.Chief))
        assertTrue(deep.canGoBack)
        assertEquals(Screen.Chat, deep.back()!!.screen)
    }

    @Test fun backFromADeepTabStepsOutOfTheStackBeforeItGoesHome() {
        val n = NavState().select(Tab.Settings).push(Dest(Screen.Commands))
        val one = n.back()!!
        assertEquals(Tab.Settings, one.tab); assertEquals(Screen.AppSettings, one.screen)
        val two = one.back()!!
        assertEquals(Tab.Chat, two.tab)
    }

    @Test fun theChiefsChatOpensOnTheChatTabFromAnywhere() {
        val n = NavState().select(Tab.Bots).push(wren).show(Tab.Chat, Dest(Screen.Chief))
        assertEquals(Tab.Chat, n.tab); assertEquals(listOf(Dest(Screen.Chat), Dest(Screen.Chief)), n.stack)
        assertEquals(listOf(Dest(Screen.Bots), wren), n.stacks.getValue(Tab.Bots))   // the Bots tab is undisturbed
    }

    @Test fun pushingWhatIsAlreadyOnTopDoesNothing() {
        val n = NavState().select(Tab.Bots).push(wren)
        assertSame(n, n.push(wren))
    }

    @Test fun aNewThreadTakesItsRealIdWhenTheFirstTaskIsSent() {
        val fresh = Dest(Screen.Thread, "wren", "(new)")
        val n = NavState().select(Tab.Bots).push(wren).push(fresh).replaceTop(wrenThread)
        assertEquals(listOf(Dest(Screen.Bots), wren, wrenThread), n.stack)
    }

    @Test fun anotherBotsSettingsReplaceTheOnesOnTop() {
        val n = NavState().push(Dest(Screen.Settings, "wren")).replaceTop(Dest(Screen.Settings, "quill"))
        assertEquals(listOf(Dest(Screen.Chat), Dest(Screen.Settings, "quill")), n.stack)
    }
}
