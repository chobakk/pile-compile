plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
}

// Read-only GitHub token (Contents: read on chobakk/pile-compile-usage). Missing file = the app says so instead of syncing.
val viewerToken = rootProject.file("viewer.key").let { if (it.exists()) it.readText().trim() else "" }

android {
    namespace = "com.pilecompile.viewer"
    compileSdk = 37

    defaultConfig {
        applicationId = "com.pilecompile.viewer"
        minSdk = 26
        targetSdk = 36
        versionCode = 22
        versionName = "1.2.12"
        buildConfigField("String", "VIEWER_TOKEN", "\"$viewerToken\"")
    }

    // One fixed key kept with the project: an update installs over the old app only if both are signed with the same key.
    signingConfigs {
        create("viewer") {
            storeFile = rootProject.file("viewer.jks")
            storePassword = "android"; keyAlias = "androiddebugkey"; keyPassword = "android"
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.getByName("viewer")
        }
        debug { signingConfig = signingConfigs.getByName("viewer") }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    testOptions { unitTests.isIncludeAndroidResources = true }
    buildFeatures {
        compose = true
        buildConfig = true
    }
}

dependencies {
    implementation(platform(libs.compose.bom))
    implementation(libs.compose.ui)
    implementation(libs.compose.material3)
    implementation(libs.compose.icons)
    implementation(libs.activity.compose)
    implementation(libs.lifecycle.viewmodel.compose)
    implementation(libs.coroutines.android)
    testImplementation(libs.junit)
    // screenshots of the real screens rendered on the PC (gradlew screenshots), since the emulator can't run here
    testImplementation(libs.robolectric)
    testImplementation(platform(libs.compose.bom))
    testImplementation(libs.compose.ui.test)
    debugImplementation(libs.compose.ui.test.manifest)
}
