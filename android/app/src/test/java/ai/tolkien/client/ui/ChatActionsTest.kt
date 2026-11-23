package ai.tolkien.client.ui

import ai.tolkien.client.crew.ChatItem
import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class ChatActionsTest {
    @Test fun snippetFlattensNewlinesAndTruncates() {
        val raw = "First line\nsecond line " + "a".repeat(200)
        val out = ChatActionFormatter.snippet(raw, 40)
        assertFalse(out.contains("\n"))
        assertTrue(out.length <= 40)
        assertTrue(out.endsWith("\u2026"))
    }

    @Test fun decorateOutgoingWrapsReplyQuote() {
        val out = ChatActionFormatter.decorateOutgoing(
            typed = "Sounds good",
            replyWho = "Roam",
            replySnippet = "Found three articles",
            forkContext = null,
        )
        assertEquals("> Roam: Found three articles\n\nSounds good", out)
    }

    @Test fun decorateOutgoingPrependsForkContext() {
        val out = ChatActionFormatter.decorateOutgoing(
            typed = "Try another angle",
            replyWho = null,
            replySnippet = null,
            forkContext = "Forked from earlier conversation:\nYou: hi",
        )
        assertEquals("Forked from earlier conversation:\nYou: hi\n\nTry another angle", out)
    }

    @Test fun decorateOutgoingLeavesSlashCommandsUntouched() {
        val out = ChatActionFormatter.decorateOutgoing(
            typed = "/help",
            replyWho = "TolkienAI",
            replySnippet = "Welcome",
            forkContext = "Forked from earlier conversation:\nYou: hi",
        )
        assertEquals("/help", out)
    }

    @Test fun buildForkContextSlicesUpToTargetMessage() {
        val items = listOf(
            ChatItem.Message("m1", true, "First question", 1000.0),
            ChatItem.Message("m2", false, "First answer", 1001.0),
            ChatItem.Message("m3", true, "Later unrelated", 1002.0),
        )
        val ctx = ChatActionFormatter.buildForkContext(items, "m2", "Roam")
        assertTrue(ctx.contains("You: First question"))
        assertTrue(ctx.contains("Roam: First answer"))
        assertFalse(ctx.contains("Later unrelated"))
    }

    @Test fun toggleReactionAddsAndRemovesCleanly() {
        val map0 = emptyMap<String, List<String>>()
        val map1 = ChatActionFormatter.toggleReaction(map0, "msg-1", "\uD83D\uDC4D")
        assertEquals(listOf("\uD83D\uDC4D"), map1["msg-1"])
        val map2 = ChatActionFormatter.toggleReaction(map1, "msg-1", "\uD83D\uDC4D")
        assertFalse(map2.containsKey("msg-1"))
    }

    @Test fun togglePinAddsAndRemoves() {
        val s1 = ChatActionFormatter.togglePin(emptySet(), "msg-9")
        assertTrue("msg-9" in s1)
        val s2 = ChatActionFormatter.togglePin(s1, "msg-9")
        assertFalse("msg-9" in s2)
    }
}
