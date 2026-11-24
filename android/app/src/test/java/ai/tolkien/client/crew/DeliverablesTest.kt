package ai.tolkien.client.crew

import kotlin.test.Test
import kotlin.test.assertEquals

/** Whether a finished task's own answer names a real library file, so chat can offer "Open" and never a dead button. */
class DeliverablesTest {
    @Test fun namesAFileThatIsBothMentionedAndInTheLibrary() {
        assertEquals(
            listOf("reports/q3.csv"),
            Deliverables.named("Done - see reports/q3.csv for the numbers.", listOf("reports/q3.csv", "notes.txt")),
        )
    }

    @Test fun ignoresAPathThatLooksFileShapedButIsNotInTheLibrary() {
        assertEquals(emptyList(), Deliverables.named("Done - see reports/made-up.csv for the numbers.", listOf("notes.txt")))
    }

    @Test fun ignoresALibraryFileThatTheAnswerNeverMentions() {
        assertEquals(emptyList(), Deliverables.named("All set, nothing to attach.", listOf("notes.txt")))
    }

    @Test fun doesNotMatchAPathThatIsOnlyPartOfALongerWord() {
        assertEquals(emptyList(), Deliverables.named("See archive/reports/q3.csv.bak for the raw export.", listOf("q3.csv")))
    }

    @Test fun matchesAPathAtTheVeryStartOrEndOfTheText() {
        assertEquals(listOf("notes.txt"), Deliverables.named("notes.txt", listOf("notes.txt")))
    }

    @Test fun matchesEachNamedFileOnceEvenIfMentionedTwice() {
        assertEquals(
            listOf("notes.txt"),
            Deliverables.named("See notes.txt, also notes.txt again.", listOf("notes.txt")),
        )
    }

    @Test fun returnsNothingForBlankResultOrEmptyLibrary() {
        assertEquals(emptyList(), Deliverables.named("", listOf("notes.txt")))
        assertEquals(emptyList(), Deliverables.named("See notes.txt", emptyList()))
    }
}
