package ai.tolkien.client.api

import kotlin.test.Test
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith
import kotlin.test.assertFalse
import kotlin.test.assertTrue

class BaseUrlGuardTest {
    @Test fun acceptsTailnetHttpsNameWithPortAndTrimsSlash() {
        assertEquals("https://box.tail1234.ts.net:8443", BaseUrlGuard.check(" https://box.tail1234.ts.net:8443/ "))
    }

    @Test fun acceptsTailnetIpOverHttpAndHttps() {
        assertEquals("http://100.100.1.5:8787", BaseUrlGuard.check("http://100.100.1.5:8787"))
        assertEquals("https://100.64.0.1", BaseUrlGuard.check("https://100.64.0.1"))
        assertEquals("http://100.127.255.254", BaseUrlGuard.check("http://100.127.255.254"))
    }

    @Test fun rejectsEdgesOfTheCgnatRange() {
        assertFalse(BaseUrlGuard.isTailnetIp("100.63.255.255"))
        assertFalse(BaseUrlGuard.isTailnetIp("100.128.0.0"))
        assertFalse(BaseUrlGuard.isTailnetIp("101.64.0.1"))
        assertFalse(BaseUrlGuard.isTailnetIp("100.64.0"))
        assertFalse(BaseUrlGuard.isTailnetIp("100.64.0.300"))
    }

    @Test fun rejectsPublicAndPlainHttpNames() {
        for (bad in listOf("https://example.com", "http://example.com", "http://192.168.1.10:8787",
            "http://box.tail1234.ts.net", "ftp://100.64.0.1", "box.tail1234.ts.net", "https://", "")) {
            assertFailsWith<IllegalArgumentException>("should reject '$bad'") { BaseUrlGuard.check(bad) }
        }
    }

    @Test fun rejectsLookAlikeHosts() {
        assertFailsWith<IllegalArgumentException> { BaseUrlGuard.check("https://evil.com/.ts.net") }
        assertFailsWith<IllegalArgumentException> { BaseUrlGuard.check("https://box.ts.net.evil.com") }
        assertFailsWith<IllegalArgumentException> { BaseUrlGuard.check("https://user:pw@box.tail1234.ts.net") }
    }

    @Test fun loopbackOnlyWhenAllowed() {
        assertFailsWith<IllegalArgumentException> { BaseUrlGuard.check("http://127.0.0.1:8787") }
        assertEquals("http://127.0.0.1:8787", BaseUrlGuard.check("http://127.0.0.1:8787", allowLoopback = true))
        assertTrue(BaseUrlGuard.isLoopback("localhost"))
        assertFailsWith<IllegalArgumentException> { BaseUrlGuard.check("http://10.0.0.1", allowLoopback = true) }
    }
}
