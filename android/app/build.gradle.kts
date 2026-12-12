plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

val isPlayDistribution = (project.findProperty("playDistribution")?.toString()?.toBooleanStrictOrNull() == true)

android {
    namespace = "ai.tolkien.client"
    compileSdk = 35

    defaultConfig {
        applicationId = "ai.tolkien.client"
        minSdk = 26
        targetSdk = 35
        versionCode = 15
        versionName = "0.5.11"
        // Sideloaded/direct builds support full SMS relay once permissions are granted;
        // set -PplayDistribution=true for a Play Store build where full SMS is honestly blocked with alternatives.
        buildConfigField("boolean", "IS_PLAY_DISTRIBUTION", isPlayDistribution.toString())
    }
    androidResources {
        // Keep bundled Fable MP4 videos uncompressed in both Debug and Release APKs
        // so MediaPlayer can stream directly from res/raw via AssetFileDescriptor.
        noCompress += "mp4"
    }
    buildTypes {
        debug {
            // Debug builds may talk to loopback (adb reverse -> the server). Release never.
            buildConfigField("boolean", "ALLOW_LOOPBACK", "true")
        }
        release {
            isMinifyEnabled = false
            buildConfigField("boolean", "ALLOW_LOOPBACK", "false")
        }
    }
    testOptions {
        unitTests.all {
            it.useTestNG()
            it.testLogging { showStandardStreams = true; events("passed", "failed", "skipped") }
            // Live test is opt-in; pass the environment through untouched.
            System.getenv("TOLKIENAI_LIVE_URL")?.let { v -> it.environment("TOLKIENAI_LIVE_URL", v) }
            System.getenv("TOLKIENAI_LIVE_CODE")?.let { v -> it.environment("TOLKIENAI_LIVE_CODE", v) }
            // The crew acceptance tests run against the scratch rig (tools/crew_rig.py); also opt-in.
            System.getenv("TOLKIENAI_RIG_URL")?.let { v -> it.environment("TOLKIENAI_RIG_URL", v) }
            System.getenv("TOLKIENAI_RIG_CONTROL")?.let { v -> it.environment("TOLKIENAI_RIG_CONTROL", v) }
            // A desktop JDK refuses the PATCH verb on HttpURLConnection (Android's accepts it); the tests
            // set it by reflection, which needs java.net opened. Test JVM only — nothing ships with this.
            it.jvmArgs("--add-opens", "java.base/java.net=ALL-UNNAMED")
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions { jvmTarget = "17" }
    buildFeatures {
        compose = true
        buildConfig = true
    }
}

// Every dependency here is Apache-2.0 (tests use TestNG, Apache-2.0; JUnit is EPL and deliberately not used).
// Networking uses the platform HttpURLConnection; JSON uses kotlinx-serialization-json's
// tree API (no compiler plugin) so the API client runs on a plain JVM for tests.
dependencies {
    implementation(platform("androidx.compose:compose-bom:2024.10.01"))
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.activity:activity-compose:1.9.3")
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.8.7")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.9.0")
    implementation("org.jetbrains.kotlinx:kotlinx-serialization-json:1.7.3")
    // QR pairing: CameraX (Apache-2.0) for the preview, ZXing core (Apache-2.0) to decode. Not ML Kit.
    implementation("androidx.camera:camera-camera2:1.3.4")
    implementation("androidx.camera:camera-lifecycle:1.3.4")
    implementation("androidx.camera:camera-view:1.3.4")
    implementation("com.google.zxing:core:3.5.3")

    testImplementation("org.testng:testng:7.10.2")
    testImplementation("org.jetbrains.kotlin:kotlin-test-testng:2.0.21")
}
