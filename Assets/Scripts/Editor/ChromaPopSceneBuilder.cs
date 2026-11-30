using System;
using System.Collections.Generic;
using System.IO;
using ChromaPop.Bootstrap;
using ChromaPop.Gameplay;
using UnityEditor.Android;
using ChromaPop.UI;
using TMPro;
using UniTx.Audio;
using UniTx.Core;
using UniTx.Resources;
using UniTx.Widgets;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace ChromaPop.Editor
{
    public static class ChromaPopSceneBuilder
    {
        [MenuItem("ChromaPop/Configure Android Production")]
        public static void ConfigureAndroidProduction()
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.txstudios.chromapopasmr");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;

            EditorUserBuildSettings.buildAppBundle = true;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = "/home/tx/.android/txstudios-chromapop-upload.keystore";
            PlayerSettings.Android.keyaliasName = "chromapop_upload";

            var iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/app_icon_1024.png");
            if (iconTex != null)
            {
                // Standard application icon (all sizes)
                PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { iconTex }, IconKind.Application);

                // Adaptive icon for Android 8.0+ (API 26+)
                // Foreground = full artwork, Background = solid brand purple
                var bgTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/app_icon_bg_1024.png");
                if (bgTex == null)
                {
                    // Create a solid brand-colour background texture if it doesn't exist yet
                    bgTex = new Texture2D(1, 1, TextureFormat.RGB24, false);
                    bgTex.SetPixel(0, 0, new Color(0.44f, 0.35f, 0.80f));
                    bgTex.Apply();
                    var bgBytes = bgTex.EncodeToPNG();
                    File.WriteAllBytes("Assets/Art/UI/app_icon_bg_1024.png", bgBytes);
                    AssetDatabase.ImportAsset("Assets/Art/UI/app_icon_bg_1024.png");
                    bgTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/app_icon_bg_1024.png");
                }
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android,
                    UnityEditor.Android.AndroidPlatformIconKind.Adaptive,
                    new[]
                    {
                        CreateAdaptiveIcon(iconTex, bgTex)
                    });
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[ChromaPopSceneBuilder] Configured Android production PlayerSettings (com.txstudios.chromapopasmr, IL2CPP, ARM64, AAB, upload keystore).");
        }

        [MenuItem("ChromaPop/Build Android Production AAB")]
        public static void BuildAndroidProductionAab()
        {
            ConfigureAndroidProduction();

            var pass = Environment.GetEnvironmentVariable("CHROMA_KEYSTORE_PASS");
            if (!string.IsNullOrEmpty(pass))
            {
                PlayerSettings.Android.keystorePass = pass;
                PlayerSettings.Android.keyaliasPass = pass;
            }

            AddressableAssetSettings.CleanPlayerContent();
            AddressableAssetSettings.BuildPlayerContent(out var addrResult);
            if (!string.IsNullOrEmpty(addrResult.Error))
            {
                throw new InvalidOperationException($"Addressables build failed: {addrResult.Error}");
            }

            Directory.CreateDirectory("Build");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = "Build/ChromaPopASMR-v1.0.0.aab",
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Android AAB build failed: {report.summary.result} ({report.summary.totalErrors} errors)");
            }

            Debug.Log($"[ChromaPopSceneBuilder] Android AAB built successfully: {options.locationPathName} ({report.summary.totalSize / (1024f * 1024f):F2} MB)");
        }

        [MenuItem("ChromaPop/Build Project & Scene")]
        public static void BuildAll()
        {
            EnsureTag("WidgetsParent");
            ConfigureRenderPipeline();
            ConfigureTexturesAnd9Slice();
            BuildSpriteAtlas();
            BuildAudioConfigs();
            BuildWidgetPrefabs();
            BuildUniTxConfigAndAssetData();
            ConfigureAddressables();
            BuildMainScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ChromaPopSceneBuilder] Full project, assets, Addressables, widgets, and Main scene built successfully.");
        }

        private static void EnsureTag(string tagName)
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var tagsProp = tagManager.FindProperty("tags");
            for (var i = 0; i < tagsProp.arraySize; i++)
            {
                if (tagsProp.GetArrayElementAtIndex(i).stringValue == tagName) return;
            }
            tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
            tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = tagName;
            tagManager.ApplyModifiedProperties();
        }

        private static void ConfigureRenderPipeline()
        {
            Directory.CreateDirectory("Assets/Settings");
            const string urpAssetPath = "Assets/Settings/ChromaPopURPAsset.asset";
            var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(urpAssetPath);
            if (urpAsset == null)
            {
                var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, "Assets/Settings/ChromaPopURPRenderer.asset");
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                urpAsset.supportsHDR = false;
                urpAsset.msaaSampleCount = 1;
                urpAsset.useSRPBatcher = true;
                AssetDatabase.CreateAsset(urpAsset, urpAssetPath);
            }

            if (GraphicsSettings.defaultRenderPipeline != urpAsset)
            {
                GraphicsSettings.defaultRenderPipeline = urpAsset;
                QualitySettings.renderPipeline = urpAsset;
            }
        }

        private static void ConfigureTexturesAnd9Slice()
        {
            var allTexGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art" });
            foreach (var guid in allTexGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                var dirty = false;
                var fileName = Path.GetFileNameWithoutExtension(path);

                if (fileName.EndsWith("_regions"))
                {
                    if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                    if (!importer.isReadable) { importer.isReadable = true; dirty = true; }
                    if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; dirty = true; }
                    if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                    if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                    {
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                        dirty = true;
                    }
                    if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
                }
                else if (fileName == "crayon_grain_256" || fileName == "glitter_sparkle_256")
                {
                    if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                    if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; dirty = true; }
                }
                else if (fileName == "paper_grain_1024")
                {
                    if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; dirty = true; }
                }
                else if (path.Contains("/UI/") || path.Contains("/Pens/") || path.Contains("/VFX/"))
                {
                    if (importer.textureType != TextureImporterType.Sprite)
                    {
                        importer.textureType = TextureImporterType.Sprite;
                        dirty = true;
                    }
                    if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }

                    if (fileName == "ui_card_frame_128")
                    {
                        importer.spriteBorder = new Vector4(28, 28, 28, 28);
                        dirty = true;
                    }
                    else if (fileName == "ui_button_pill_128")
                    {
                        importer.spriteBorder = new Vector4(36, 36, 36, 36);
                        dirty = true;
                    }
                }

                if (dirty) importer.SaveAndReimport();
            }
        }

        private static void BuildSpriteAtlas()
        {
            Directory.CreateDirectory("Assets/Art/Atlas");
            const string atlasPath = "Assets/Art/Atlas/ChromaPopUIAtlas.spriteatlasv2";
            var existing = AssetDatabase.LoadAssetAtPath<SpriteAtlasAsset>(atlasPath);
            if (existing != null) return;

            var atlas = new SpriteAtlasAsset();
            var iconsFolder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/Art/UI/Icons");
            var panelsFolder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/Art/UI/Panels");
            var list = new List<UnityEngine.Object>();
            if (iconsFolder != null) list.Add(iconsFolder);
            if (panelsFolder != null) list.Add(panelsFolder);
            if (list.Count > 0) atlas.Add(list.ToArray());

            SpriteAtlasAsset.Save(atlas, atlasPath);
            AssetDatabase.ImportAsset(atlasPath);

            if (AssetImporter.GetAtPath(atlasPath) is SpriteAtlasImporter importer)
            {
                importer.packingSettings = new SpriteAtlasPackingSettings
                {
                    enableRotation = false,
                    enableTightPacking = false,
                    padding = 4
                };
                importer.SaveAndReimport();
            }
        }

        private static void BuildAudioConfigs()
        {
            Directory.CreateDirectory("Assets/Audio/Configs");
            var wavGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio" });
            foreach (var guid in wavGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;

                var key = Path.GetFileNameWithoutExtension(path);
                var cfgPath = $"Assets/Audio/Configs/{key}.asset";
                var cfg = AssetDatabase.LoadAssetAtPath<UniAudioConfig>(cfgPath);
                if (cfg == null)
                {
                    cfg = ScriptableObject.CreateInstance<UniAudioConfig>();
                    AssetDatabase.CreateAsset(cfg, cfgPath);
                }

                var isMusic = key.StartsWith("bgm_");
                var so = new SerializedObject(cfg);
                var dataProp = so.FindProperty("_data");
                dataProp.FindPropertyRelative("_clip").objectReferenceValue = clip;
                dataProp.FindPropertyRelative("_volume").floatValue = isMusic ? 0.55f : 0.85f;
                dataProp.FindPropertyRelative("_pitch").floatValue = 1f;
                dataProp.FindPropertyRelative("_loop").boolValue = isMusic;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(cfg);
            }
        }

        private static void BuildWidgetPrefabs()
        {
            Directory.CreateDirectory("Assets/Prefabs/Widgets");

            var cardSprite = LoadSprite("Assets/Art/UI/Panels/ui_card_frame_128.png");
            var pillSprite = LoadSprite("Assets/Art/UI/Panels/ui_button_pill_128.png");
            var swatchSprite = LoadSprite("Assets/Art/UI/Panels/ui_swatch_ring_128.png");
            var bgSprite = LoadSprite("Assets/Art/UI/Panels/studio_bg_1024.png");

            var iconBack = LoadSprite("Assets/Art/UI/Icons/icon_back.png");
            var iconUndo = LoadSprite("Assets/Art/UI/Icons/icon_undo.png");
            var iconHint = LoadSprite("Assets/Art/UI/Icons/icon_hint.png");
            var iconShop = LoadSprite("Assets/Art/UI/Icons/icon_shop.png");
            var iconSettings = LoadSprite("Assets/Art/UI/Icons/icon_settings.png");
            var iconCoin = LoadSprite("Assets/Art/UI/Icons/icon_coin.png");
            var iconStar = LoadSprite("Assets/Art/UI/Icons/icon_star.png");
            var iconLock = LoadSprite("Assets/Art/UI/Icons/icon_lock.png");
            var iconCheck = LoadSprite("Assets/Art/UI/Icons/icon_check.png");

            BuildHomeGalleryPrefab(cardSprite, pillSprite, bgSprite, iconShop, iconSettings, iconCoin, iconStar, iconLock, iconCheck);
            BuildColoringGameplayPrefab(cardSprite, pillSprite, swatchSprite, bgSprite, iconBack, iconUndo, iconHint);
            BuildLevelCompletePrefab(cardSprite, pillSprite, iconStar, iconCoin);
            BuildPenShopPrefab(cardSprite, pillSprite, iconCoin);
            BuildSettingsPrefab(cardSprite, pillSprite);
        }

        private static void BuildHomeGalleryPrefab(
            Sprite cardSprite, Sprite pillSprite, Sprite bgSprite,
            Sprite iconShop, Sprite iconSettings, Sprite iconCoin, Sprite iconStar, Sprite iconLock, Sprite iconCheck)
        {
            var root = CreateFullScreenWidgetRoot("HomeGalleryWidget", bgSprite, new Color(0.97f, 0.95f, 0.99f, 1f));
            var safe = CreateSafeContainer(root.transform);

            // Header
            var header = CreateRect("Header", safe.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -140), new Vector2(0, 0));
            var title = CreateTmp("Title", header, "Chroma Pop ASMR", 46, FontStyles.Bold, new Color(0.20f, 0.17f, 0.28f, 1f), TextAlignmentOptions.Left);
            SetOffsets(title.rectTransform, 40, 20, -340, -20);

            var coinPill = CreateImageObj("CoinPill", header, pillSprite, new Color(1f, 0.96f, 0.85f, 1f), Image.Type.Sliced);
            AnchorRect(coinPill.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-280, 0), new Vector2(170, 68));
            var coinIcon = CreateImageObj("CoinIcon", coinPill.transform, iconCoin, new Color(1f, 0.78f, 0.20f, 1f));
            AnchorRect(coinIcon.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(34, 0), new Vector2(40, 40));
            var coinsText = CreateTmp("CoinsText", coinPill.transform, "60", 30, FontStyles.Bold, new Color(0.24f, 0.19f, 0.12f, 1f), TextAlignmentOptions.Center);
            SetOffsets(coinsText.rectTransform, 64, 8, -14, -8);

            var shopBtn = CreateIconButton("ShopButton", header, pillSprite, iconShop, new Color(0.55f, 0.44f, 0.96f, 1f), Color.white);
            AnchorRect(shopBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-140, 0), new Vector2(74, 74));

            var settingsBtn = CreateIconButton("SettingsButton", header, pillSprite, iconSettings, new Color(0.92f, 0.90f, 0.96f, 1f), new Color(0.24f, 0.21f, 0.30f, 1f));
            AnchorRect(settingsBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-54, 0), new Vector2(74, 74));

            // Category Tabs
            var catBar = CreateRect("CategoryTabs", safe.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -225), new Vector2(0, -145));
            var catLayout = catBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            catLayout.padding = new RectOffset(28, 28, 8, 8);
            catLayout.spacing = 14;
            catLayout.childForceExpandWidth = true;
            catLayout.childForceExpandHeight = true;

            var catTabPrefab = CreateTextButton("CategoryTabTemplate", catBar, pillSprite, "All", 22, Color.white, new Color(0.24f, 0.21f, 0.30f, 1f));
            catTabPrefab.gameObject.SetActive(false);

            // ScrollRect Grid
            var scrollGo = CreateRect("GalleryScroll", safe.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            SetOffsets(scrollGo, 24, 24, -24, -238);
            var scrollRect = scrollGo.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollGo.gameObject.AddComponent<RectMask2D>();

            var content = CreateRect("Content", scrollGo, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1f);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(465, 540);
            grid.spacing = new Vector2(24, 24);
            grid.padding = new RectOffset(16, 16, 16, 40);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.content = content;

            // Page Card Template
            var cardView = CreatePageCardTemplate(content, cardSprite, pillSprite, iconStar, iconLock, iconCheck);
            cardView.gameObject.SetActive(false);

            var widget = root.AddComponent<HomeGalleryWidget>();
            var so = new SerializedObject(widget);
            so.FindProperty("_coinsText").objectReferenceValue = coinsText;
            so.FindProperty("_shopButton").objectReferenceValue = shopBtn;
            so.FindProperty("_settingsButton").objectReferenceValue = settingsBtn;
            so.FindProperty("_categoryTabContainer").objectReferenceValue = catBar;
            so.FindProperty("_categoryTabPrefab").objectReferenceValue = catTabPrefab;
            so.FindProperty("_cardContainer").objectReferenceValue = content;
            so.FindProperty("_cardPrefab").objectReferenceValue = cardView;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Widgets/HomeGalleryWidget.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static PageCardView CreatePageCardTemplate(
            Transform parent, Sprite cardSprite, Sprite pillSprite, Sprite iconStar, Sprite iconLock, Sprite iconCheck)
        {
            var cardImg = CreateImageObj("PageCardTemplate", parent, cardSprite, Color.white, Image.Type.Sliced);
            cardImg.raycastTarget = true;
            var btn = cardImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = cardImg;

            var backdrop = CreateImageObj("ArtworkBackdrop", cardImg.transform, cardSprite, new Color(0.99f, 0.97f, 0.94f, 1f), Image.Type.Sliced);
            SetOffsets(backdrop.rectTransform, 20, 120, -20, -20);

            var thumb = CreateImageObj("ThumbnailOutline", backdrop.transform, null, Color.white);
            thumb.preserveAspect = true;
            SetOffsets(thumb.rectTransform, 18, 18, -18, -18);

            var title = CreateTmp("Title", cardImg.transform, "Page Title", 28, FontStyles.Bold, new Color(0.20f, 0.17f, 0.28f, 1f), TextAlignmentOptions.Left);
            SetOffsets(title.rectTransform, 24, 52, -24, -415);

            var category = CreateTmp("Category", cardImg.transform, "Category", 20, FontStyles.Normal, new Color(0.48f, 0.45f, 0.56f, 1f), TextAlignmentOptions.Left);
            SetOffsets(category.rectTransform, 24, 18, -180, -455);

            var starsRow = CreateRect("StarsRow", cardImg.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-130, 16), new Vector2(-20, 52));
            var starIcons = new Image[3];
            for (var i = 0; i < 3; i++)
            {
                var star = CreateImageObj($"Star_{i}", starsRow, iconStar, new Color(1f, 0.78f, 0.22f, 1f));
                AnchorRect(star.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18 + i * 34, 0), new Vector2(28, 28));
                starIcons[i] = star;
            }

            var completedBadge = CreateImageObj("CompletedBadge", cardImg.transform, pillSprite, new Color(0.36f, 0.84f, 0.58f, 1f), Image.Type.Sliced);
            AnchorRect(completedBadge.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-42, -42), new Vector2(46, 46));
            var checkIcon = CreateImageObj("Check", completedBadge.transform, iconCheck, Color.white);
            AnchorRect(checkIcon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26, 26));

            var lockBadge = CreateImageObj("LockBadge", cardImg.transform, cardSprite, new Color(0.12f, 0.10f, 0.18f, 0.62f), Image.Type.Sliced);
            SetOffsets(lockBadge.rectTransform, 20, 120, -20, -20);
            var lockIcon = CreateImageObj("LockIcon", lockBadge.transform, iconLock, Color.white);
            AnchorRect(lockIcon.rectTransform, new Vector2(0.5f, 0.58f), new Vector2(0.5f, 0.58f), Vector2.zero, new Vector2(64, 64));
            var costText = CreateTmp("CostText", lockBadge.transform, "75", 32, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            AnchorRect(costText.rectTransform, new Vector2(0.5f, 0.36f), new Vector2(0.5f, 0.36f), Vector2.zero, new Vector2(160, 48));

            var view = cardImg.gameObject.AddComponent<PageCardView>();
            var so = new SerializedObject(view);
            so.FindProperty("_button").objectReferenceValue = btn;
            so.FindProperty("_cardBackground").objectReferenceValue = cardImg;
            so.FindProperty("_thumbnailOutline").objectReferenceValue = thumb;
            so.FindProperty("_completedTintBackdrop").objectReferenceValue = backdrop;
            so.FindProperty("_titleText").objectReferenceValue = title;
            so.FindProperty("_categoryText").objectReferenceValue = category;
            so.FindProperty("_lockBadge").objectReferenceValue = lockBadge.gameObject;
            so.FindProperty("_unlockCostText").objectReferenceValue = costText;
            so.FindProperty("_completedBadge").objectReferenceValue = completedBadge.gameObject;
            var starsProp = so.FindProperty("_starIcons");
            starsProp.arraySize = 3;
            for (var i = 0; i < 3; i++) starsProp.GetArrayElementAtIndex(i).objectReferenceValue = starIcons[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            return view;
        }

        private static void BuildColoringGameplayPrefab(
            Sprite cardSprite, Sprite pillSprite, Sprite swatchSprite, Sprite bgSprite,
            Sprite iconBack, Sprite iconUndo, Sprite iconHint)
        {
            var root = CreateFullScreenWidgetRoot("ColoringGameplayWidget", bgSprite, new Color(0.97f, 0.95f, 0.99f, 1f));
            var safe = CreateSafeContainer(root.transform);

            // Top Bar
            var topBar = CreateRect("TopBar", safe.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -145), new Vector2(0, 0));
            var backBtn = CreateIconButton("BackButton", topBar, pillSprite, iconBack, Color.white, new Color(0.24f, 0.21f, 0.30f, 1f));
            AnchorRect(backBtn.GetComponent<RectTransform>(), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(68, 0), new Vector2(78, 78));

            var titleText = CreateTmp("PageTitle", topBar, "Strawberry Boba", 34, FontStyles.Bold, new Color(0.20f, 0.17f, 0.28f, 1f), TextAlignmentOptions.Center);
            AnchorRect(titleText.rectTransform, new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.68f), Vector2.zero, new Vector2(460, 46));

            var phasePrompt = CreateTmp("PhasePrompt", topBar, "Hold & Trace the Outline!", 24, FontStyles.Bold, new Color(0.55f, 0.44f, 0.96f, 1f), TextAlignmentOptions.Center);
            AnchorRect(phasePrompt.rectTransform, new Vector2(0.5f, 0.26f), new Vector2(0.5f, 0.26f), Vector2.zero, new Vector2(500, 34));

            var undoBtn = CreateIconButton("UndoButton", topBar, pillSprite, iconUndo, Color.white, new Color(0.24f, 0.21f, 0.30f, 1f));
            AnchorRect(undoBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-156, 0), new Vector2(74, 74));

            var hintBtn = CreateIconButton("HintButton", topBar, pillSprite, iconHint, new Color(1f, 0.85f, 0.32f, 1f), new Color(0.24f, 0.18f, 0.10f, 1f));
            AnchorRect(hintBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-66, 0), new Vector2(74, 74));

            // Progress Bar
            var progBg = CreateImageObj("ProgressBg", safe.transform, pillSprite, new Color(0.89f, 0.86f, 0.94f, 1f), Image.Type.Sliced);
            AnchorRect(progBg.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -172), new Vector2(720, 20));
            var progFill = CreateImageObj("ProgressFill", progBg.transform, pillSprite, new Color(1f, 0.42f, 0.56f, 1f), Image.Type.Filled);
            progFill.fillMethod = Image.FillMethod.Horizontal;
            progFill.fillAmount = 0f;
            SetOffsets(progFill.rectTransform, 0, 0, 0, 0);

            // Target Color Mini Guide
            var targetBadge = CreateImageObj("TargetGuide", safe.transform, pillSprite, Color.white, Image.Type.Sliced);
            AnchorRect(targetBadge.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -238), new Vector2(380, 66));
            var targetSwatch = CreateImageObj("TargetSwatch", targetBadge.transform, swatchSprite, new Color(1f, 0.65f, 0.75f, 1f));
            AnchorRect(targetSwatch.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(38, 0), new Vector2(44, 44));
            var targetRegionText = CreateTmp("TargetRegionName", targetBadge.transform, "Cup Body", 26, FontStyles.Bold, new Color(0.22f, 0.19f, 0.30f, 1f), TextAlignmentOptions.Left);
            SetOffsets(targetRegionText.rectTransform, 76, 8, -24, -8);

            var resetBtn = CreateTextButton("ResetButton", safe.transform, pillSprite, "Reset", 20, new Color(0.95f, 0.94f, 0.98f, 1f), new Color(0.45f, 0.42f, 0.52f, 1f));
            AnchorRect(resetBtn.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-84, -238), new Vector2(120, 56));

            // Center Artboard Card
            var artShadow = CreateImageObj("ArtboardShadow", safe.transform, cardSprite, new Color(0.22f, 0.16f, 0.30f, 0.12f), Image.Type.Sliced);
            AnchorRect(artShadow.rectTransform, new Vector2(0.5f, 0.53f), new Vector2(0.5f, 0.53f), new Vector2(0, -14), new Vector2(920, 920));

            var artFrame = CreateImageObj("ArtboardFrame", safe.transform, cardSprite, Color.white, Image.Type.Sliced);
            AnchorRect(artFrame.rectTransform, new Vector2(0.5f, 0.53f), new Vector2(0.5f, 0.53f), Vector2.zero, new Vector2(900, 900));

            var canvasGo = new GameObject("ColoringCanvas", typeof(RectTransform), typeof(RawImage), typeof(ColoringCanvasController));
            canvasGo.transform.SetParent(artFrame.transform, false);
            var canvasRect = canvasGo.GetComponent<RectTransform>();
            SetOffsets(canvasRect, 20, 20, -20, -20);
            var rawImg = canvasGo.GetComponent<RawImage>();
            rawImg.raycastTarget = true;

            // Guide & Inked LineRenderers for Stage 1
            var guideLine = CreateLineRenderer("GuideTraceLine", canvasGo.transform, new Color(0.65f, 0.62f, 0.72f, 0.65f), 0.035f);
            var inkedLine = CreateLineRenderer("InkedTraceLine", canvasGo.transform, new Color(0.12f, 0.11f, 0.18f, 1f), 0.045f);

            // Hint Ring
            var hintRing = CreateImageObj("HintRing", canvasGo.transform, swatchSprite, new Color(1f, 0.42f, 0.56f, 0.45f));
            AnchorRect(hintRing.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64, 64));

            // Pop Particles
            var pfxGo = new GameObject("PopParticles", typeof(ParticleSystem));
            pfxGo.transform.SetParent(canvasGo.transform, false);
            var pfx = pfxGo.GetComponent<ParticleSystem>();
            var main = pfx.main;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = 0.45f;
            main.startSpeed = 2.5f;
            main.startSize = 0.25f;
            var emission = pfx.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
            var shape = pfx.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.25f;

            // Pen Follower
            var penGo = new GameObject("PenFollower", typeof(RectTransform), typeof(PenToolFollower));
            penGo.transform.SetParent(canvasGo.transform, false);
            var penRect = penGo.GetComponent<RectTransform>();
            penRect.pivot = new Vector2(0.5f, 0.05f);
            penRect.sizeDelta = new Vector2(140, 280);
            var penShadow = CreateImageObj("Shadow", penGo.transform, null, new Color(0f, 0f, 0f, 0.16f));
            penShadow.rectTransform.sizeDelta = new Vector2(120, 240);
            var penBody = CreateImageObj("Body", penGo.transform, LoadSprite("Assets/Art/Pens/pen_classic.png"), Color.white);
            penBody.preserveAspect = true;
            SetOffsets(penBody.rectTransform, 0, 0, 0, 0);
            var penNib = CreateImageObj("NibTint", penGo.transform, swatchSprite, new Color(1f, 0.42f, 0.56f, 1f));
            AnchorRect(penNib.rectTransform, new Vector2(0.5f, 0.05f), new Vector2(0.5f, 0.05f), Vector2.zero, new Vector2(28, 28));
            penGo.SetActive(false);

            var penFollower = penGo.GetComponent<PenToolFollower>();
            var penSo = new SerializedObject(penFollower);
            penSo.FindProperty("_penRect").objectReferenceValue = penRect;
            penSo.FindProperty("_penBodyImage").objectReferenceValue = penBody;
            penSo.FindProperty("_nibTintImage").objectReferenceValue = penNib;
            penSo.FindProperty("_shadowImage").objectReferenceValue = penShadow;
            penSo.ApplyModifiedPropertiesWithoutUndo();

            var canvasCtrl = canvasGo.GetComponent<ColoringCanvasController>();
            var ctrlSo = new SerializedObject(canvasCtrl);
            ctrlSo.FindProperty("_canvasImage").objectReferenceValue = rawImg;
            ctrlSo.FindProperty("_canvasRect").objectReferenceValue = canvasRect;
            ctrlSo.FindProperty("_penFollower").objectReferenceValue = penFollower;
            ctrlSo.FindProperty("_hintRingRect").objectReferenceValue = hintRing.rectTransform;
            ctrlSo.FindProperty("_popParticles").objectReferenceValue = pfx;
            ctrlSo.FindProperty("_guideTraceLine").objectReferenceValue = guideLine;
            ctrlSo.FindProperty("_inkedTraceLine").objectReferenceValue = inkedLine;
            ctrlSo.FindProperty("_paperGrainTex").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/paper_grain_1024.png");
            ctrlSo.FindProperty("_crayonGrainTex").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/crayon_grain_256.png");
            ctrlSo.FindProperty("_glitterSparkleTex").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/glitter_sparkle_256.png");
            ctrlSo.FindProperty("_brushMaskTex").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/brush_soft_128.png");
            ctrlSo.FindProperty("_paperCanvasShader").objectReferenceValue = Shader.Find("ChromaPop/PaperCanvasURP");
            ctrlSo.FindProperty("_brushStampShader").objectReferenceValue = Shader.Find("Hidden/ChromaPop/RegionBrushStamp");
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();

            // Bottom Thumb Dock: Brush Styles + Swatch Palette
            var brushBar = CreateRect("BrushStyles", safe.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 175), new Vector2(0, 245));
            var brushLayout = brushBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            brushLayout.padding = new RectOffset(40, 40, 6, 6);
            brushLayout.spacing = 16;
            brushLayout.childForceExpandWidth = true;
            brushLayout.childForceExpandHeight = true;

            var brushBtnPrefab = CreateTextButton("BrushStyleTemplate", brushBar, pillSprite, "Smooth Marker", 22, Color.white, new Color(0.24f, 0.21f, 0.30f, 1f));
            brushBtnPrefab.gameObject.SetActive(false);

            var swatchDock = CreateImageObj("SwatchDock", safe.transform, cardSprite, Color.white, Image.Type.Sliced);
            AnchorRect(swatchDock.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 92), new Vector2(980, 132));
            var swatchContainer = CreateRect("Swatches", swatchDock.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var swatchLayout = swatchContainer.gameObject.AddComponent<HorizontalLayoutGroup>();
            swatchLayout.padding = new RectOffset(28, 28, 16, 16);
            swatchLayout.spacing = 18;
            swatchLayout.childAlignment = TextAnchor.MiddleCenter;
            swatchLayout.childForceExpandWidth = false;
            swatchLayout.childForceExpandHeight = false;

            var swatchBtnPrefab = CreateSwatchButton("SwatchTemplate", swatchContainer, swatchSprite);
            swatchBtnPrefab.gameObject.SetActive(false);

            var widget = root.AddComponent<ColoringGameplayWidget>();
            var so = new SerializedObject(widget);
            so.FindProperty("_canvasController").objectReferenceValue = canvasCtrl;
            so.FindProperty("_penFollower").objectReferenceValue = penFollower;
            so.FindProperty("_backButton").objectReferenceValue = backBtn;
            so.FindProperty("_undoButton").objectReferenceValue = undoBtn;
            so.FindProperty("_hintButton").objectReferenceValue = hintBtn;
            so.FindProperty("_resetButton").objectReferenceValue = resetBtn;
            so.FindProperty("_pageTitleText").objectReferenceValue = titleText;
            so.FindProperty("_phasePromptText").objectReferenceValue = phasePrompt;
            so.FindProperty("_progressFillBar").objectReferenceValue = progFill;
            so.FindProperty("_targetColorPreview").objectReferenceValue = targetSwatch;
            so.FindProperty("_targetRegionNameText").objectReferenceValue = targetRegionText;
            so.FindProperty("_swatchContainer").objectReferenceValue = swatchContainer;
            so.FindProperty("_swatchButtonPrefab").objectReferenceValue = swatchBtnPrefab;
            so.FindProperty("_brushStyleContainer").objectReferenceValue = brushBar;
            so.FindProperty("_brushStyleButtonPrefab").objectReferenceValue = brushBtnPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Widgets/ColoringGameplayWidget.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void BuildLevelCompletePrefab(Sprite cardSprite, Sprite pillSprite, Sprite iconStar, Sprite iconCoin)
        {
            var root = CreateFullScreenWidgetRoot("LevelCompleteWidget", null, new Color(0.10f, 0.08f, 0.16f, 0.62f));
            var safe = CreateSafeContainer(root.transform);

            var panel = CreateImageObj("PanelCard", safe.transform, cardSprite, Color.white, Image.Type.Sliced);
            AnchorRect(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840, 880));

            var title = CreateTmp("Title", panel.transform, "Masterpiece!", 44, FontStyles.Bold, new Color(0.20f, 0.17f, 0.28f, 1f), TextAlignmentOptions.Center);
            AnchorRect(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -100), new Vector2(740, 80));

            var starsRow = CreateRect("StarsRow", panel.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -250), new Vector2(460, 130));
            var starImages = new Image[3];
            for (var i = 0; i < 3; i++)
            {
                var star = CreateImageObj($"Star_{i}", starsRow, iconStar, new Color(1f, 0.78f, 0.22f, 1f));
                AnchorRect(star.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 140, i == 1 ? 18 : 0), new Vector2(110, 110));
                starImages[i] = star;
            }

            var coinPill = CreateImageObj("RewardPill", panel.transform, pillSprite, new Color(1f, 0.95f, 0.80f, 1f), Image.Type.Sliced);
            AnchorRect(coinPill.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(300, 96));
            var coinIcon = CreateImageObj("CoinIcon", coinPill.transform, iconCoin, new Color(1f, 0.78f, 0.20f, 1f));
            AnchorRect(coinIcon.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(56, 0), new Vector2(54, 54));
            var coinsText = CreateTmp("CoinsEarned", coinPill.transform, "+30", 40, FontStyles.Bold, new Color(0.24f, 0.19f, 0.12f, 1f), TextAlignmentOptions.Center);
            SetOffsets(coinsText.rectTransform, 92, 10, -24, -10);

            var nextBtn = CreateTextButton("NextButton", panel.transform, pillSprite, "Next Page", 32, new Color(1f, 0.42f, 0.56f, 1f), Color.white);
            AnchorRect(nextBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 260), new Vector2(620, 96));

            var replayBtn = CreateTextButton("ReplayButton", panel.transform, pillSprite, "Color Again", 28, new Color(0.55f, 0.44f, 0.96f, 1f), Color.white);
            AnchorRect(replayBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-160, 130), new Vector2(290, 84));

            var galleryBtn = CreateTextButton("GalleryButton", panel.transform, pillSprite, "Gallery", 28, new Color(0.92f, 0.90f, 0.96f, 1f), new Color(0.24f, 0.21f, 0.30f, 1f));
            AnchorRect(galleryBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(160, 130), new Vector2(290, 84));

            var widget = root.AddComponent<LevelCompleteWidget>();
            var so = new SerializedObject(widget);
            so.FindProperty("_panelCard").objectReferenceValue = panel.rectTransform;
            so.FindProperty("_titleText").objectReferenceValue = title;
            so.FindProperty("_coinsEarnedText").objectReferenceValue = coinsText;
            var starsProp = so.FindProperty("_starImages");
            starsProp.arraySize = 3;
            for (var i = 0; i < 3; i++) starsProp.GetArrayElementAtIndex(i).objectReferenceValue = starImages[i];
            so.FindProperty("_nextPageButton").objectReferenceValue = nextBtn;
            so.FindProperty("_replayButton").objectReferenceValue = replayBtn;
            so.FindProperty("_galleryButton").objectReferenceValue = galleryBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Widgets/LevelCompleteWidget.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void BuildPenShopPrefab(Sprite cardSprite, Sprite pillSprite, Sprite iconCoin)
        {
            var root = CreateFullScreenWidgetRoot("PenShopWidget", null, new Color(0.10f, 0.08f, 0.16f, 0.62f));
            var safe = CreateSafeContainer(root.transform);

            var panel = CreateImageObj("PanelCard", safe.transform, cardSprite, Color.white, Image.Type.Sliced);
            AnchorRect(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880, 1280));

            var title = CreateTmp("Title", panel.transform, "Pen Studio", 42, FontStyles.Bold, new Color(0.20f, 0.17f, 0.28f, 1f), TextAlignmentOptions.Left);
            SetOffsets(title.rectTransform, 44, 40, -340, -36);

            var coinsText = CreateTmp("CoinsText", panel.transform, "60", 32, FontStyles.Bold, new Color(0.85f, 0.55f, 0.10f, 1f), TextAlignmentOptions.Right);
            AnchorRect(coinsText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-170, -68), new Vector2(160, 56));

            var closeBtn = CreateTextButton("CloseButton", panel.transform, pillSprite, "X", 28, new Color(0.92f, 0.90f, 0.96f, 1f), new Color(0.24f, 0.21f, 0.30f, 1f));
            AnchorRect(closeBtn.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-72, -68), new Vector2(72, 72));

            var gridGo = CreateRect("ItemsGrid", panel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            SetOffsets(gridGo, 36, 40, -36, -150);
            var grid = gridGo.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(380, 320);
            grid.spacing = new Vector2(24, 24);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;

            var itemBtn = CreateTextButton("PenItemTemplate", gridGo, cardSprite, "Classic Marker\nEQUIPPED", 24, Color.white, new Color(0.20f, 0.17f, 0.28f, 1f));
            var preview = CreateImageObj("Preview", itemBtn.transform, null, Color.white);
            preview.preserveAspect = true;
            AnchorRect(preview.rectTransform, new Vector2(0.5f, 0.65f), new Vector2(0.5f, 0.65f), Vector2.zero, new Vector2(140, 140));
            var itemLabel = itemBtn.GetComponentInChildren<TMP_Text>();
            AnchorRect(itemLabel.rectTransform, new Vector2(0.5f, 0.22f), new Vector2(0.5f, 0.22f), Vector2.zero, new Vector2(340, 90));
            itemBtn.gameObject.SetActive(false);

            var widget = root.AddComponent<PenShopWidget>();
            var so = new SerializedObject(widget);
            so.FindProperty("_coinsText").objectReferenceValue = coinsText;
            so.FindProperty("_closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("_itemContainer").objectReferenceValue = gridGo;
            so.FindProperty("_itemButtonPrefab").objectReferenceValue = itemBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Widgets/PenShopWidget.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void BuildSettingsPrefab(Sprite cardSprite, Sprite pillSprite)
        {
            var root = CreateFullScreenWidgetRoot("SettingsWidget", null, new Color(0.10f, 0.08f, 0.16f, 0.62f));
            var safe = CreateSafeContainer(root.transform);

            var panel = CreateImageObj("PanelCard", safe.transform, cardSprite, Color.white, Image.Type.Sliced);
            AnchorRect(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 860));

            var title = CreateTmp("Title", panel.transform, "Settings", 42, FontStyles.Bold, new Color(0.20f, 0.17f, 0.28f, 1f), TextAlignmentOptions.Left);
            AnchorRect(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(220, -76), new Vector2(360, 64));

            var closeBtn = CreateTextButton("CloseButton", panel.transform, pillSprite, "Done", 26, new Color(0.55f, 0.44f, 0.96f, 1f), Color.white);
            AnchorRect(closeBtn.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-115, -76), new Vector2(150, 68));

            var musicSlider = CreateLabeledSlider("MusicVolume", panel.transform, "Music", -220, pillSprite);
            var sfxSlider = CreateLabeledSlider("SfxVolume", panel.transform, "ASMR SFX", -340, pillSprite);
            var hapticsToggle = CreateLabeledToggle("HapticsToggle", panel.transform, "Haptic Feedback", -460, pillSprite);
            var traceToggle = CreateLabeledToggle("TraceToggle", panel.transform, "Outline Trace Step", -560, pillSprite);

            var resetBtn = CreateTextButton("ResetProgressButton", panel.transform, pillSprite, "Reset Progress", 26, new Color(0.98f, 0.88f, 0.90f, 1f), new Color(0.75f, 0.20f, 0.30f, 1f));
            AnchorRect(resetBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 185), new Vector2(460, 82));

            var privacyBtn = CreateTextButton("PrivacyPolicyButton", panel.transform, pillSprite, "Privacy Policy", 24, new Color(0.92f, 0.90f, 0.98f, 1f), new Color(0.44f, 0.38f, 0.70f, 1f));
            AnchorRect(privacyBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 90), new Vector2(460, 72));

            var widget = root.AddComponent<SettingsWidget>();
            var so = new SerializedObject(widget);
            so.FindProperty("_musicSlider").objectReferenceValue = musicSlider;
            so.FindProperty("_sfxSlider").objectReferenceValue = sfxSlider;
            so.FindProperty("_hapticsToggle").objectReferenceValue = hapticsToggle;
            so.FindProperty("_traceToggle").objectReferenceValue = traceToggle;
            so.FindProperty("_resetProgressButton").objectReferenceValue = resetBtn;
            so.FindProperty("_privacyPolicyButton").objectReferenceValue = privacyBtn;
            so.FindProperty("_closeButton").objectReferenceValue = closeBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Widgets/SettingsWidget.prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void BuildUniTxConfigAndAssetData()
        {
            Directory.CreateDirectory("Assets/Resources");

            const string configPath = "Assets/Resources/UniTxConfig.asset";
            var config = AssetDatabase.LoadAssetAtPath<UniTxConfig>(configPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<UniTxConfig>();
                AssetDatabase.CreateAsset(config, configPath);
            }

            const string assetDataPath = "Assets/Resources/WidgetAssetData.asset";
            var assetData = AssetDatabase.LoadAssetAtPath<AssetData>(assetDataPath);
            if (assetData == null)
            {
                assetData = ScriptableObject.CreateInstance<AssetData>();
                AssetDatabase.CreateAsset(assetData, assetDataPath);
            }

            var widgetNames = new[]
            {
                "HomeGalleryWidget",
                "ColoringGameplayWidget",
                "LevelCompleteWidget",
                "PenShopWidget",
                "SettingsWidget"
            };

            var so = new SerializedObject(assetData);
            so.FindProperty("_id").stringValue = "WidgetAssetData";
            var assetsProp = so.FindProperty("_assets");
            assetsProp.arraySize = widgetNames.Length;

            for (var i = 0; i < widgetNames.Length; i++)
            {
                var prefabPath = $"Assets/Prefabs/Widgets/{widgetNames[i]}.prefab";
                var guid = AssetDatabase.AssetPathToGUID(prefabPath);
                var elem = assetsProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("_key").stringValue = widgetNames[i];
                var refProp = elem.FindPropertyRelative("_reference");
                refProp.FindPropertyRelative("m_AssetGUID").stringValue = guid;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(assetData);
        }

        private static void ConfigureAddressables()
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);

            RegisterFolderInGroup(settings, "Content", "Assets/Content", "*.json", "content");
            RegisterFolderInGroup(settings, "Art", "Assets/Art/Pages", "*.png", "art");
            RegisterFolderInGroup(settings, "Art", "Assets/Art/Pages", "*.json", "art");
            RegisterFolderInGroup(settings, "Art", "Assets/Art/Pens", "*.png", "art");
            RegisterFolderInGroup(settings, "Audio", "Assets/Audio/Configs", "*.asset", "audio");
            RegisterFolderInGroup(settings, "Widgets", "Assets/Prefabs/Widgets", "*.prefab", "widgets");
            RegisterSingleAsset(settings, "Widgets", "Assets/Resources/WidgetAssetData.asset", "WidgetAssetData", "widgets");

            EditorUtility.SetDirty(settings);
        }

        private static void RegisterFolderInGroup(AddressableAssetSettings settings, string groupName, string folder, string pattern, string label)
        {
            if (!Directory.Exists(folder)) return;
            var group = GetOrCreateGroup(settings, groupName);
            settings.AddLabel(label);

            foreach (var file in Directory.GetFiles(folder, pattern))
            {
                var assetPath = file.Replace('\\', '/');
                var address = Path.GetFileNameWithoutExtension(assetPath);
                RegisterEntry(settings, group, assetPath, address, label);
            }
        }

        private static void RegisterSingleAsset(AddressableAssetSettings settings, string groupName, string assetPath, string address, string label)
        {
            var group = GetOrCreateGroup(settings, groupName);
            settings.AddLabel(label);
            RegisterEntry(settings, group, assetPath, address, label);
        }

        private static void RegisterEntry(AddressableAssetSettings settings, AddressableAssetGroup group, string assetPath, string address, string label)
        {
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            if (string.IsNullOrEmpty(guid)) return;

            var entry = settings.CreateOrMoveEntry(guid, group, false, false);
            entry.address = address;
            entry.SetLabel(label, true, true, false);
        }

        private static AddressableAssetGroup GetOrCreateGroup(AddressableAssetSettings settings, string groupName)
        {
            var group = settings.FindGroup(groupName);
            if (group != null) return group;

            return settings.CreateGroup(groupName, false, false, true, null,
                typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
        }

        private static void BuildMainScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.97f, 0.95f, 0.99f, 1f);
            camGo.tag = "MainCamera";

            var eventSysGo = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("UICanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            var widgetsParent = new GameObject("WidgetsParent", typeof(RectTransform));
            widgetsParent.transform.SetParent(canvasGo.transform, false);
            widgetsParent.tag = "WidgetsParent";
            SetOffsets(widgetsParent.GetComponent<RectTransform>(), 0, 0, 0, 0);

            var bootGo = new GameObject("Bootstrap",
                typeof(AppLoader),
                typeof(BindCoreStep),
                typeof(UniTxCoreStep),
                typeof(BindChromaServicesStep),
                typeof(RegisterContentStep),
                typeof(LoadContentStep),
                typeof(LoadAudioAssetsStep),
                typeof(InitBoundServicesStep),
                typeof(ChromaPopBootstrap));

            var loader = bootGo.GetComponent<AppLoader>();
            var steps = new LoadingStepBase[]
            {
                bootGo.GetComponent<BindCoreStep>(),
                bootGo.GetComponent<UniTxCoreStep>(),
                bootGo.GetComponent<BindChromaServicesStep>(),
                bootGo.GetComponent<RegisterContentStep>(),
                bootGo.GetComponent<LoadContentStep>(),
                bootGo.GetComponent<LoadAudioAssetsStep>(),
                bootGo.GetComponent<InitBoundServicesStep>()
            };

            var loaderSo = new SerializedObject(loader);
            var stepsProp = loaderSo.FindProperty("_loadingSteps");
            stepsProp.arraySize = steps.Length;
            for (var i = 0; i < steps.Length; i++) stepsProp.GetArrayElementAtIndex(i).objectReferenceValue = steps[i];
            loaderSo.ApplyModifiedPropertiesWithoutUndo();

            var uniTxStepSo = new SerializedObject(bootGo.GetComponent<UniTxCoreStep>());
            uniTxStepSo.FindProperty("_config").objectReferenceValue = AssetDatabase.LoadAssetAtPath<UniTxConfig>("Assets/Resources/UniTxConfig.asset");
            uniTxStepSo.ApplyModifiedPropertiesWithoutUndo();

            const string scenePath = "Assets/Scenes/Main.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };
        }

        // --- UI Helpers ---

        private static GameObject CreateFullScreenWidgetRoot(string name, Sprite bgSprite, Color bgColor)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = root.GetComponent<RectTransform>();
            SetOffsets(rect, 0, 0, 0, 0);
            var bg = root.GetComponent<Image>();
            bg.sprite = bgSprite;
            bg.color = bgColor;
            bg.raycastTarget = true;
            return root;
        }

        private static RectTransform CreateSafeContainer(Transform parent)
        {
            var go = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            SetOffsets(rect, 0, 0, 0, 0);
            return rect;
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        private static Image CreateImageObj(string name, Transform parent, Sprite sprite, Color color, Image.Type type = Image.Type.Simple)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = type;
            img.raycastTarget = false;
            return img;
        }

        private static TMP_Text CreateTmp(string name, Transform parent, string text, float size, FontStyles style, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateIconButton(string name, Transform parent, Sprite bgSprite, Sprite iconSprite, Color bgColor, Color iconColor)
        {
            var bg = CreateImageObj(name, parent, bgSprite, bgColor, Image.Type.Sliced);
            bg.raycastTarget = true;
            var btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            var icon = CreateImageObj("Icon", bg.transform, iconSprite, iconColor);
            AnchorRect(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36, 36));
            return btn;
        }

        private static Button CreateTextButton(string name, Transform parent, Sprite bgSprite, string text, float size, Color bgColor, Color textColor)
        {
            var bg = CreateImageObj(name, parent, bgSprite, bgColor, Image.Type.Sliced);
            bg.raycastTarget = true;
            var btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            var tmp = CreateTmp("Label", bg.transform, text, size, FontStyles.Bold, textColor, TextAlignmentOptions.Center);
            SetOffsets(tmp.rectTransform, 12, 8, -12, -8);
            return btn;
        }

        private static Button CreateSwatchButton(string name, Transform parent, Sprite swatchSprite)
        {
            var img = CreateImageObj(name, parent, swatchSprite, Color.white);
            img.raycastTarget = true;
            img.rectTransform.sizeDelta = new Vector2(84, 84);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            return btn;
        }

        private static Slider CreateLabeledSlider(string name, Transform parent, string labelText, float posY, Sprite pillSprite)
        {
            var row = CreateRect(name, parent, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-340, posY - 40), new Vector2(340, posY + 40));
            var label = CreateTmp("Label", row, labelText, 28, FontStyles.Bold, new Color(0.22f, 0.19f, 0.30f, 1f), TextAlignmentOptions.Left);
            SetOffsets(label.rectTransform, 0, 0, -440, 0);

            var sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(row, false);
            var sliderRect = sliderGo.GetComponent<RectTransform>();
            AnchorRect(sliderRect, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-190, 0), new Vector2(360, 36));

            var bg = CreateImageObj("Background", sliderGo.transform, pillSprite, new Color(0.88f, 0.86f, 0.92f, 1f), Image.Type.Sliced);
            SetOffsets(bg.rectTransform, 0, 8, 0, -8);

            var fillArea = CreateRect("Fill Area", sliderGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var fill = CreateImageObj("Fill", fillArea, pillSprite, new Color(0.55f, 0.44f, 0.96f, 1f), Image.Type.Sliced);
            SetOffsets(fill.rectTransform, 0, 8, 0, -8);

            var handleArea = CreateRect("Handle Slide Area", sliderGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var handle = CreateImageObj("Handle", handleArea, pillSprite, Color.white, Image.Type.Sliced);
            handle.raycastTarget = true;
            handle.rectTransform.sizeDelta = new Vector2(38, 38);

            var slider = sliderGo.GetComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.value = 0.8f;
            return slider;
        }

        private static Toggle CreateLabeledToggle(string name, Transform parent, string labelText, float posY, Sprite pillSprite)
        {
            var row = CreateRect(name, parent, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-340, posY - 40), new Vector2(340, posY + 40));
            var label = CreateTmp("Label", row, labelText, 28, FontStyles.Bold, new Color(0.22f, 0.19f, 0.30f, 1f), TextAlignmentOptions.Left);
            SetOffsets(label.rectTransform, 0, 0, -520, 0);

            var toggleGo = new GameObject("Toggle", typeof(RectTransform), typeof(Toggle));
            toggleGo.transform.SetParent(row, false);
            var toggleRect = toggleGo.GetComponent<RectTransform>();
            AnchorRect(toggleRect, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-46, 0), new Vector2(76, 46));

            var bg = CreateImageObj("Background", toggleGo.transform, pillSprite, new Color(0.88f, 0.86f, 0.92f, 1f), Image.Type.Sliced);
            bg.raycastTarget = true;
            SetOffsets(bg.rectTransform, 0, 0, 0, 0);
            var check = CreateImageObj("Checkmark", bg.transform, pillSprite, new Color(0.36f, 0.84f, 0.58f, 1f), Image.Type.Sliced);
            SetOffsets(check.rectTransform, 6, 6, -6, -6);

            var toggle = toggleGo.GetComponent<Toggle>();
            toggle.targetGraphic = bg;
            toggle.graphic = check;
            toggle.isOn = true;
            return toggle;
        }

        private static LineRenderer CreateLineRenderer(string name, Transform parent, Color color, float width)
        {
            var go = new GameObject(name, typeof(LineRenderer));
            go.transform.SetParent(parent, false);
            var lr = go.GetComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.numCornerVertices = 4;
            lr.numCapVertices = 4;
            lr.startColor = color;
            lr.endColor = color;
            lr.material = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default"));
            return lr;
        }

        private static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

        private static void SetOffsets(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        private static void AnchorRect(RectTransform rect, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        private static PlatformIcon CreateAdaptiveIcon(Texture2D foreground, Texture2D background)
        {
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive);
            var icon = icons.Length > 0 ? icons[0] : new PlatformIcon();
            icon.SetTexture(foreground, 0);  // foreground layer
            icon.SetTexture(background, 1);  // background layer
            return icon;
        }
    }
}
