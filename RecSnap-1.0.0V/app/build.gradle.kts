plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

// Reads an env var and treats an empty value as "not set".
fun env(name: String): String? = System.getenv(name)?.takeIf { it.isNotBlank() }

android {
    namespace = "ks.dev.recsnap.app"
    compileSdk = 35

    defaultConfig {
        applicationId = "ks.dev.recsnap.app"
        minSdk = 29          // Android 10+ (MediaStore folders + internal game audio capture)
        targetSdk = 35
        versionCode = 1
        versionName = "1.0.0"
    }

    // Release signing.
    // By default the bundled keystore (keystore/recsnap-release.jks) is used so every CI build is
    // signed with the same key and updates install over each other. To use your own key, add the
    // GitHub secrets described in README.md - the workflow then passes them in through these variables.
    signingConfigs {
        create("release") {
            storeFile = file(env("RECSNAP_KEYSTORE") ?: "${rootDir}/keystore/recsnap-release.jks")
            storePassword = env("RECSNAP_STORE_PASSWORD") ?: "recsnap-ks-1.0.0"
            keyAlias = env("RECSNAP_KEY_ALIAS") ?: "recsnap"
            keyPassword = env("RECSNAP_KEY_PASSWORD") ?: "recsnap-ks-1.0.0"
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.getByName("release")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }

    lint {
        abortOnError = false
        checkReleaseBuilds = false
    }
}

// No third-party libraries on purpose: plain Android framework + Kotlin stdlib keeps RAM and APK size tiny.
