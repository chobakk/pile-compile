# EditActivity.Bridge: the edit pages call these by name from JavaScript
-keepclassmembers class * {
    @android.webkit.JavascriptInterface <methods>;
}
