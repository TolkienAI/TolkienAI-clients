package ai.tolkien.client.voice

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertNull

class WakePhraseMatcherTest {
    @Test fun matchesWakePhraseFollowedByAMessageInOneBreath() {
        assertEquals("what's on my calendar", WakePhraseMatcher.stripWakePhrase("Tolkien, what's on my calendar", "Tolkien"))
    }

    @Test fun matchesBareWakePhraseAsEmptyRemainder() {
        assertEquals("", WakePhraseMatcher.stripWakePhrase("tolkien", "Tolkien"))
    }

    @Test fun isCaseAndPunctuationInsensitive() {
        assertEquals("send the report", WakePhraseMatcher.stripWakePhrase("TOLKIEN!! send the report", "Tolkien"))
    }

    @Test fun refusesAPrefixThatIsNotAWholeWordMatch() {
        // "tolkienish" must not match "tolkien" -- whole words only.
        assertNull(WakePhraseMatcher.stripWakePhrase("tolkienish please", "Tolkien"))
    }

    @Test fun refusesWhenTheWakePhraseIsNotTheOpeningWords() {
        assertNull(WakePhraseMatcher.stripWakePhrase("hey there Tolkien", "Tolkien"))
    }

    @Test fun supportsAMultiWordWakePhrase() {
        assertEquals("what's next", WakePhraseMatcher.stripWakePhrase("Hey Tolkien, what's next", "Hey Tolkien"))
    }
}

class ConversationModeSessionTest {
    @Test fun startsIdleThenListensForWakeAfterStart() {
        val s = ConversationModeSession("Tolkien")
        assertEquals(ConversationPhase.Idle, s.phase)
        s.start()
        assertEquals(ConversationPhase.ListeningForWake, s.phase)
    }

    @Test fun wakePhraseWithMessageInOneBreathSendsImmediatelyAndWaitsForReply() {
        val s = ConversationModeSession("Tolkien")
        s.start()
        val sent = s.onHeardWhileWaitingForWake("Tolkien, what's the weather")
        assertEquals("what's the weather", sent)
        assertEquals(ConversationPhase.WaitingForReply, s.phase)
    }

    @Test fun bareWakePhraseMovesToListeningForMessageWithoutSendingYet() {
        val s = ConversationModeSession("Tolkien")
        s.start()
        val sent = s.onHeardWhileWaitingForWake("Tolkien")
        assertNull(sent)
        assertEquals(ConversationPhase.ListeningForMessage, s.phase)
    }

    @Test fun messageAfterABareWakePhraseIsSentAndWaitsForReply() {
        val s = ConversationModeSession("Tolkien")
        s.start()
        s.onHeardWhileWaitingForWake("Tolkien")
        val sent = s.onHeardMessage("what's the weather")
        assertEquals("what's the weather", sent)
        assertEquals(ConversationPhase.WaitingForReply, s.phase)
    }

    @Test fun somethingHeardWithoutTheWakePhraseIsIgnoredAndKeepsListening() {
        val s = ConversationModeSession("Tolkien")
        s.start()
        val sent = s.onHeardWhileWaitingForWake("just some background chatter")
        assertNull(sent)
        assertEquals(ConversationPhase.ListeningForWake, s.phase)
    }

    @Test fun replyThenSpeakingLoopsBackToListeningForTheNextWakePhrase() {
        val s = ConversationModeSession("Tolkien")
        s.start()
        s.onHeardWhileWaitingForWake("Tolkien, hello")
        s.onReplyReceived()
        assertEquals(ConversationPhase.Speaking, s.phase)
        s.onSpeakingFinished()
        assertEquals(ConversationPhase.ListeningForWake, s.phase)
    }

    @Test fun stopAlwaysReturnsToIdle() {
        val s = ConversationModeSession("Tolkien")
        s.start()
        s.onHeardWhileWaitingForWake("Tolkien, hello")
        s.stop()
        assertEquals(ConversationPhase.Idle, s.phase)
    }
}
