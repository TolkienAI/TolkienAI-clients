plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "ai.tolkien.client"
    compileSdk = 35

    defaultConfig {
        applicationId = "ai.tolkien.client"
        minSdk = 26
        targetSdk = 35
        versionCode = 2
        versionName = "0.2.0"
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

    testImplementation("org.testng:testng:7.10.2")
    testImplementation("org.jetbrains.kotlin:kotlin-test-testng:2.0.21")
}
