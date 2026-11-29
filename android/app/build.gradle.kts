plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
}

android {
    namespace = "com.motalim.adawat"
    compileSdk = 37

    defaultConfig {
        applicationId = "com.ibrata2.ibmc"
        minSdk = 29
        targetSdk = 37
        versionCode = (providers.gradleProperty("ibmc.versionCode").orNull ?: "1").toInt()
        versionName = providers.gradleProperty("ibmc.versionName").orNull ?: "2.0.0"
        ndk {
            abiFilters += listOf("arm64-v8a", "armeabi-v7a")
            // The QA run uses an x86_64 emulator.
            if (providers.gradleProperty("ibmc.qa").isPresent) abiFilters += "x86_64"
        }
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }

    // The upload key stays outside the repository: its path and passwords come from ~/.gradle/gradle.properties
    // (adawat.storeFile, adawat.storePassword, adawat.keyAlias, adawat.keyPassword). Without them, release builds are unsigned.
    val upload = providers.gradleProperty("adawat.storeFile").orNull ?: System.getenv("IBMC_STORE_FILE")
    signingConfigs {
        if (upload != null) create("upload") {
            storeFile = file(upload)
            storePassword = providers.gradleProperty("adawat.storePassword").orNull ?: System.getenv("IBMC_STORE_PASSWORD")
            keyAlias = providers.gradleProperty("adawat.keyAlias").orNull ?: System.getenv("IBMC_KEY_ALIAS")
            keyPassword = providers.gradleProperty("adawat.keyPassword").orNull ?: System.getenv("IBMC_KEY_PASSWORD")
        }
    }

    buildTypes {
        release {
            if (upload != null) signingConfig = signingConfigs.getByName("upload")
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    androidResources {
        // The OCR models are read from a copy on disk, so keep them whole.
        noCompress += "traineddata"
    }

    ndkVersion = "29.0.14206865"
    externalNativeBuild {
        cmake {
            path = file("src/main/cpp/CMakeLists.txt")
            version = "4.1.2"
        }
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }

    // The Arabic strings are shared with the Windows and Linux apps.
    sourceSets["main"].assets.directories += "../../windows/shared"
    // Sample files for the QA run, made by qa/make_samples.py.
    sourceSets["androidTest"].assets.directories += "../../qa/samples"
}

dependencies {
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.activity.compose)
    implementation(libs.androidx.lifecycle.runtime)
    implementation(libs.androidx.lifecycle.service)
    implementation(libs.androidx.exifinterface)
    implementation(libs.androidx.heifwriter)
    implementation(libs.androidx.print)
    implementation(libs.androidx.documentfile)
    implementation(libs.zxing.core)
    implementation(libs.onnxruntime.android)
    implementation(libs.tesseract)
    implementation(libs.pdfbox)
    implementation(libs.media3.transformer)
    implementation(libs.media3.effect)
    implementation(libs.media3.common)
    implementation(libs.media3.muxer)
    implementation(libs.media3.exoplayer)
    implementation(libs.media3.ui)
    implementation(libs.jsoup)
    implementation(libs.commonmark)
    implementation(libs.commonmark.tables)
    implementation(libs.kotlinx.coroutines.android)
    implementation(platform(libs.compose.bom))
    implementation(libs.compose.ui)
    implementation(libs.compose.foundation)
    implementation(libs.compose.material3)
    implementation(libs.compose.ui.tooling.preview)
    debugImplementation(libs.compose.ui.tooling)
    androidTestImplementation(libs.androidx.test.runner)
    androidTestImplementation(libs.androidx.test.junit)
}
