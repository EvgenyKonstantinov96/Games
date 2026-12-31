using System.IO;
using System.Xml.Linq;
using UnityEngine;

namespace ZombieSurvivalRun.EditorTools
{
    // Patch generated Gradle files only. No replacement Unity templates or binary SDK in source control.
    internal static class ZSRAdGradle
    {
        const string Dependency = "implementation 'com.yandex.android:mobileads:7.18.8'";
        public static void Install(string library, string source)
        {
            string gradle = Path.Combine(library,"build.gradle");
            string root = Path.GetDirectoryName(library);
            string props = Path.Combine(root,"gradle.properties");
            string java = Path.Combine(library,"src/main/java/com/zombiesurvival/ads/FloorAds.java");
            Directory.CreateDirectory(Path.GetDirectoryName(java));
            File.Copy(source,java,true);
            if (!File.ReadAllText(gradle).Contains(Dependency))
                File.AppendAllText(gradle,"\ndependencies { "+Dependency+" }\n"+
                    "android.defaultConfig.consumerProguardFiles 'floor-ads.pro'\n");
            File.WriteAllText(Path.Combine(library,"floor-ads.pro"),
                "-keep class com.zombiesurvival.ads.FloorAds { public *; }\n");
            if (!File.Exists(props) || !File.ReadAllText(props).Contains("android.useAndroidX=true"))
                File.AppendAllText(props,"\nandroid.useAndroidX=true\n");
            // Initialize explicitly with personalization and location sharing disabled.
            string manifest = Path.Combine(library,"src/main/AndroidManifest.xml");
            var doc = XDocument.Load(manifest);
            XNamespace android="http://schemas.android.com/apk/res/android";
            XNamespace tools="http://schemas.android.com/tools";
            var app=doc.Root.Element("application");
            if(app==null) { app=new XElement("application"); doc.Root.Add(app); }
            const string provider="com.yandex.mobile.ads.core.initializer.MobileAdsInitializeProvider";
            foreach (var node in app.Elements("provider"))
                if ((string)node.Attribute(android+"name")==provider) return;
            doc.Root.SetAttributeValue(XNamespace.Xmlns+"tools",tools.NamespaceName);
            app.Add(new XElement("provider",new XAttribute(android+"name",provider),
                new XAttribute(android+"authorities","${applicationId}.MobileAdsInitializeProvider"),
                new XAttribute(tools+"node","remove")));
            doc.Save(manifest);
        }
    }

#if UNITY_ANDROID
    public sealed class ZSRYandexBuild : UnityEditor.Android.IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 500;
        public void OnPostGenerateGradleAndroidProject(string path) =>
            ZSRAdGradle.Install(path,Path.GetFullPath(Path.Combine(Application.dataPath,"../Tools/Android/FloorAds.java")));
    }
#endif
}
