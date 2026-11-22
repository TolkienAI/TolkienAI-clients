package ai.tolkien.client.auth

import kotlin.test.Test
import kotlin.test.assertEquals

class PairingPayloadTest {
    private fun parse(s: String) = PairingPayloadParser.parse(s)

    @Test fun validServeUrl() {
        assertEquals(PairingPayload.Url("https://example-server.tailnet.ts.net:8443", "4ZJB-SPUW", null),
            parse("https://example-server.tailnet.ts.net:8443/?code=4ZJB-SPUW"))
    }

    @Test fun validBridgeHttpUrl() {
        assertEquals(PairingPayload.Url("http://203.0.113.10:8082", "4ZJB-SPUW", null),
            parse("http://203.0.113.10:8082/?code=4ZJB-SPUW"))
    }

    @Test fun urlWithNameParam() {
        assertEquals(PairingPayload.Url("https://example-server.tailnet.ts.net:8443", "4ZJB-SPUW", "My Phone"),
            parse("https://example-server.tailnet.ts.net:8443/?code=4ZJB-SPUW&name=My%20Phone"))
    }

    @Test fun urlWithoutPortKeepsNoPort() {
        assertEquals(PairingPayload.Url("https://hermes.example.ts.net", "ABCD-2345", null),
            parse("https://hermes.example.ts.net/?code=ABCD-2345"))
    }

    @Test fun bareCode() {
        assertEquals(PairingPayload.BareCode("4ZJB-SPUW"), parse("4ZJB-SPUW"))
        assertEquals(PairingPayload.BareCode("4ZJB-SPUW"), parse("  4ZJB-SPUW\n"))
    }

    @Test fun garbageText() {
        assertEquals(PairingPayload.Invalid, parse("hello world"))
        assertEquals(PairingPayload.Invalid, parse(""))
        assertEquals(PairingPayload.Invalid, parse("ftp://host/?code=ABCD-2345"))
        assertEquals(PairingPayload.Invalid, parse("4zjb-spuw-extra"))
    }

    @Test fun urlWithNoCodeParam() {
        assertEquals(PairingPayload.Invalid, parse("https://example-server.tailnet.ts.net:8443/?name=Pixel"))
        assertEquals(PairingPayload.Invalid, parse("https://example-server.tailnet.ts.net:8443/"))
    }

    @Test fun urlWithEmptyCode() {
        assertEquals(PairingPayload.Invalid, parse("https://example-server.tailnet.ts.net:8443/?code="))
        assertEquals(PairingPayload.Invalid, parse("https://example-server.tailnet.ts.net:8443/?code=%20&name=x"))
    }
}
