using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Jex.Utility.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jex.Utility.Tests
{
    public sealed class JexSaveTests
    {
        private string _tempDir;

        private sealed class SavePayload
        {
            public int Level;
            public string Name;
        }

        private sealed class OuterBagDto
        {
            public JexSaveBag Extra;
        }

        private sealed class UnityTypesDto
        {
            public Vector2 Vec2;
            public Vector3 Vec3;
            public Vector4 Vec4;
            public Quaternion Rot;
            public Color Col;
            public Color32 Col32;
            public Vector3? OptionalSet;
            public Vector3? OptionalNull;
        }

        private sealed class CustomVector2Converter : JsonConverter<Vector2>
        {
            public override void WriteJson(JsonWriter writer, Vector2 value, JsonSerializer serializer)
            {
                writer.WriteStartObject();
                writer.WritePropertyName("cx");
                writer.WriteValue(value.x + 100f);
                writer.WritePropertyName("cy");
                writer.WriteValue(value.y + 100f);
                writer.WriteEndObject();
            }

            public override Vector2 ReadJson(JsonReader reader, Type objectType, Vector2 existingValue,
                bool hasExistingValue, JsonSerializer serializer)
            {
                var obj = JObject.Load(reader);
                return new Vector2(obj["cx"].Value<float>() - 100f, obj["cy"].Value<float>() - 100f);
            }
        }

        [SetUp]
        public void SetUp()
        {
            JexSaveManager.ResetForTesting();
            _tempDir = Path.Combine(Path.GetTempPath(), "JexSaveTests_" + Guid.NewGuid().ToString("N"));
            JexSaveManager.Configure(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            JexSaveManager.ResetForTesting();
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        [Test]
        public void SlotIdValidationRejectsUnsafeAndWhitespaceValues()
        {
            var invalid = new[]
            {
                null,
                "",
                "   ",
                " slot",
                "slot ",
                ".",
                "..",
                "a/b",
                "a\\b",
                "slot:1",
                "slot*1",
                "slot?1",
                "slot\"1",
                "slot<1",
                "slot>1",
                "slot|1",
                "slot\n1"
            };

            for (var i = 0; i < invalid.Length; i++)
            {
                LogAssert.Expect(LogType.Error, $"[JexSave] Invalid slotId '{invalid[i]}'.");
                Assert.That(JexSaveManager.IsValidSlotId(invalid[i]), Is.False);
            }

            Assert.That(JexSaveManager.IsValidSlotId("slot_01-auto"), Is.True);
        }

        [UnityTest]
        public IEnumerator NullAndUnityObjectPayloadsAreRejectedAndCancellationPropagates() =>
            TaskTestExtensions.Run(async () =>
            {
                LogAssert.Expect(LogType.Error, "[JexSave] Cannot save null data for type 'SavePayload'.");
                Assert.That(await JexSaveManager.SaveAsync<SavePayload>("slot1", null), Is.False);
                Assert.That(JexSaveManager.Exists("slot1"), Is.False);

                Directory.CreateDirectory(_tempDir);
                File.WriteAllText(Path.Combine(_tempDir, "slot1.json"), "null");
                var (nullOk, nullData) = await JexSaveManager.LoadAsync<SavePayload>("slot1");
                Assert.That(nullOk, Is.False);
                Assert.That(nullData, Is.Null);

                var go = new GameObject("TempSaveManagerTestObject");
                try
                {
                    LogAssert.Expect(LogType.Error, "[JexSave] Cannot save UnityEngine.Object for type 'GameObject'.");
                    Assert.That(await JexSaveManager.SaveAsync("bad", go), Is.False);

                    LogAssert.Expect(LogType.Error, "[JexSave] Cannot load UnityEngine.Object type 'GameObject'.");
                    var (goOk, goLoaded) = await JexSaveManager.LoadAsync<GameObject>("bad");
                    Assert.That(goOk, Is.False);
                    Assert.That(goLoaded, Is.Null);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }

                using var cts = new CancellationTokenSource();
                cts.Cancel();
                var threwOnSave = false;
                try
                {
                    await JexSaveManager.SaveAsync("slot1", new SavePayload { Level = 1 }, cts.Token);
                }
                catch (OperationCanceledException)
                {
                    threwOnSave = true;
                }

                var threwOnLoad = false;
                try
                {
                    await JexSaveManager.LoadAsync<SavePayload>("slot1", cts.Token);
                }
                catch (OperationCanceledException)
                {
                    threwOnLoad = true;
                }

                Assert.That(threwOnSave, Is.True);
                Assert.That(threwOnLoad, Is.True);
            });

        [UnityTest]
        public IEnumerator SaveLoadExistsAndDeleteManagePrimaryBackupAndTempFiles() =>
            TaskTestExtensions.Run(async () =>
            {
                Assert.That(JexSaveManager.Exists("slot1"), Is.False);
                Assert.That(await JexSaveManager.SaveAsync("slot1", new SavePayload { Level = 1, Name = "V1" }),
                    Is.True);
                Assert.That(await JexSaveManager.SaveAsync("slot1", new SavePayload { Level = 2, Name = "V2" }),
                    Is.True);
                Assert.That(JexSaveManager.Exists("slot1"), Is.True);

                var (ok, loaded) = await JexSaveManager.LoadAsync<SavePayload>("slot1");
                Assert.That(ok, Is.True);
                Assert.That(loaded.Level, Is.EqualTo(2));
                Assert.That(loaded.Name, Is.EqualTo("V2"));

                File.WriteAllText(Path.Combine(_tempDir, "slot1.json.tmp"), "temp");
                Assert.That(JexSaveManager.Delete("slot1"), Is.True);
                Assert.That(File.Exists(Path.Combine(_tempDir, "slot1.json")), Is.False);
                Assert.That(File.Exists(Path.Combine(_tempDir, "slot1.json.bak")), Is.False);
                Assert.That(File.Exists(Path.Combine(_tempDir, "slot1.json.tmp")), Is.False);
                Assert.That(JexSaveManager.Exists("slot1"), Is.False);
            });

        [UnityTest]
        public IEnumerator CorruptPrimaryAndTrailingGarbageRecoverFromBackupAndPreserveBackup() =>
            TaskTestExtensions.Run(async () =>
            {
                Assert.That(await JexSaveManager.SaveAsync("slot1", new SavePayload { Level = 1, Name = "First" }),
                    Is.True);
                Assert.That(await JexSaveManager.SaveAsync("slot1", new SavePayload { Level = 2, Name = "Second" }),
                    Is.True);

                var mainPath = Path.Combine(_tempDir, "slot1.json");
                var backupPath = Path.Combine(_tempDir, "slot1.json.bak");
                File.WriteAllText(mainPath, "{corrupt");

                var (ok, loaded) = await JexSaveManager.LoadAsync<SavePayload>("slot1");
                Assert.That(ok, Is.True);
                Assert.That(loaded.Level, Is.EqualTo(1));
                Assert.That(loaded.Name, Is.EqualTo("First"));

                var healedMain = JsonConvert.DeserializeObject<SavePayload>(File.ReadAllText(mainPath));
                var preservedBackup = JsonConvert.DeserializeObject<SavePayload>(File.ReadAllText(backupPath));
                Assert.That(healedMain.Level, Is.EqualTo(1));
                Assert.That(preservedBackup.Level, Is.EqualTo(1));

                JexSaveManager.Configure(_tempDir, new JsonSerializerSettings());
                File.WriteAllText(mainPath, "{\"Level\":99,\"Name\":\"Bad\"}garbage");

                var (trailingOk, trailingLoaded) = await JexSaveManager.LoadAsync<SavePayload>("slot1");
                Assert.That(trailingOk, Is.True);
                Assert.That(trailingLoaded.Level, Is.EqualTo(1));
            });

        [UnityTest]
        public IEnumerator MissingPrimaryWithValidOrCorruptBackupBehavesSafely() =>
            TaskTestExtensions.Run(async () =>
            {
                Assert.That(await JexSaveManager.SaveAsync("slot1", new SavePayload { Level = 3, Name = "First" }),
                    Is.True);
                Assert.That(await JexSaveManager.SaveAsync("slot1", new SavePayload { Level = 4, Name = "Second" }),
                    Is.True);

                var mainPath = Path.Combine(_tempDir, "slot1.json");
                File.Delete(mainPath);

                var (ok, loaded) = await JexSaveManager.LoadAsync<SavePayload>("slot1");
                Assert.That(ok, Is.True);
                Assert.That(loaded.Level, Is.EqualTo(3));
                Assert.That(File.Exists(mainPath), Is.True);

                var warnings = new List<string>();
                Application.LogCallback onLog = (condition, _, type) =>
                {
                    if (type == LogType.Warning) warnings.Add(condition);
                };
                Application.logMessageReceived += onLog;

                try
                {
                    File.WriteAllText(Path.Combine(_tempDir, "corrupt.json.bak"), "{corrupt");

                    var (corruptOk, corruptData) = await JexSaveManager.LoadAsync<SavePayload>("corrupt");
                    Assert.That(corruptOk, Is.False);
                    Assert.That(corruptData, Is.Null);
                    Assert.That(warnings.Count, Is.EqualTo(1));
                }
                finally
                {
                    Application.logMessageReceived -= onLog;
                }
            });

        [UnityTest]
        public IEnumerator JexSaveBagRoundtripsAllTypesAndPreservesUntouchedAndIsoStrings() =>
            TaskTestExtensions.Run(async () =>
            {
                var unityDto = new UnityTypesDto
                {
                    Vec2 = new Vector2(1.5f, -2.25f),
                    Vec3 = new Vector3(3f, 4f, -5.5f),
                    Vec4 = new Vector4(1f, 2f, 3f, 4f),
                    Rot = new Quaternion(0.1f, 0.2f, 0.3f, 0.9f),
                    Col = new Color(0.25f, 0.5f, 0.75f, 1f),
                    Col32 = new Color32(10, 20, 30, 255),
                    OptionalSet = new Vector3(7f, 8f, 9f),
                    OptionalNull = null
                };

                var bag = new JexSaveBag();
                Assert.That(bag.Set("gold", 500), Is.True);
                Assert.That(bag.Set("volume", 0.75f), Is.True);
                Assert.That(bag.Set("name", "Hero"), Is.True);
                Assert.That(bag.Set("hardcore", true), Is.True);
                Assert.That(bag.Set("pos", new Vector3(1f, 2f, 3f)), Is.True);
                Assert.That(bag.Set("tint", Color.cyan), Is.True);
                Assert.That(bag.Set("items", new List<string> { "Sword", "Shield" }), Is.True);
                Assert.That(bag.Set("unity", unityDto), Is.True);
                Assert.That(bag.Set("timestamp", "2026-12-09T18:30:00+08:00"), Is.True);

                Assert.That(await JexSaveManager.SaveAsync("bag_slot", bag), Is.True);

                var mainPath = Path.Combine(_tempDir, "bag_slot.json");
                var raw = File.ReadAllText(mainPath);
                raw = raw.Substring(0, raw.Length - 1) +
                      ",\"untouched\":{\"ts\":\"2026-12-09T18:30:00+08:00\",\"n\":42},\"nullEntry\":null}";
                File.WriteAllText(mainPath, raw);

                var (ok, loaded) = await JexSaveManager.LoadAsync<JexSaveBag>("bag_slot");
                Assert.That(ok, Is.True);
                Assert.That(loaded.Get("gold", 0), Is.EqualTo(500));
                Assert.That(loaded.Get("volume", 0f), Is.EqualTo(0.75f));
                Assert.That(loaded.Get("name", ""), Is.EqualTo("Hero"));
                Assert.That(loaded.Get("hardcore", false), Is.True);
                Assert.That(loaded.Get("pos", Vector3.zero), Is.EqualTo(new Vector3(1f, 2f, 3f)));
                Assert.That(loaded.Get("tint", Color.black), Is.EqualTo(Color.cyan));
                Assert.That(loaded.Get<List<string>>("items"), Is.EqualTo(new[] { "Sword", "Shield" }));
                Assert.That(loaded.Get("timestamp", ""), Is.EqualTo("2026-12-09T18:30:00+08:00"));
                Assert.That(loaded.Get("missing", 42), Is.EqualTo(42));

                var loadedUnity = loaded.Get<UnityTypesDto>("unity");
                Assert.That(loadedUnity.Vec2, Is.EqualTo(unityDto.Vec2));
                Assert.That(loadedUnity.Vec3, Is.EqualTo(unityDto.Vec3));
                Assert.That(loadedUnity.Vec4, Is.EqualTo(unityDto.Vec4));
                Assert.That(loadedUnity.Rot, Is.EqualTo(unityDto.Rot));
                Assert.That(loadedUnity.Col, Is.EqualTo(unityDto.Col));
                Assert.That(loadedUnity.Col32, Is.EqualTo(unityDto.Col32));
                Assert.That(loadedUnity.OptionalSet, Is.EqualTo(unityDto.OptionalSet));
                Assert.That(loadedUnity.OptionalNull, Is.Null);

                LogAssert.Expect(LogType.Warning, "[JexSave] Save entry 'nullEntry' is null.");
                Assert.That(loaded.TryGet<SavePayload>("nullEntry", out _), Is.False);

                LogAssert.Expect(LogType.Warning,
                    new System.Text.RegularExpressions.Regex("Failed to deserialize save entry 'name'"));
                Assert.That(loaded.TryGet<int>("name", out _), Is.False);

                Assert.That(loaded.Set("gold", 999), Is.True);
                Assert.That(await JexSaveManager.SaveAsync("bag_slot", loaded), Is.True);
                var resavedJson = File.ReadAllText(mainPath);
                Assert.That(resavedJson, Does.Contain("\"untouched\":{\"ts\":\"2026-12-09T18:30:00+08:00\",\"n\":42}"));

                var keys = new List<string>();
                loaded.GetKeys(keys);
                Assert.That(keys, Does.Contain("gold"));
                Assert.That(loaded.HasKey("gold"), Is.True);
                Assert.That(loaded.Remove("gold"), Is.True);
                Assert.That(loaded.HasKey("gold"), Is.False);

                LogAssert.Expect(LogType.Error, "[JexSave] Invalid save key ' bad '.");
                Assert.That(loaded.Set(" bad ", 1), Is.False);

                LogAssert.Expect(LogType.Error, "[JexSave] Cannot set null value for key 'nullVec'; use Remove instead.");
                Assert.That(loaded.Set<Vector3?>("nullVec", null), Is.False);

                var go = new GameObject("TempBagTestObject");
                try
                {
                    LogAssert.Expect(LogType.Error, "[JexSave] Cannot save UnityEngine.Object for key 'go'.");
                    Assert.That(loaded.Set("go", go), Is.False);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }

                loaded.Clear();
                Assert.That(loaded.Count, Is.EqualTo(0));

                Assert.That(await JexSaveManager.SaveAsync("outer_null_bag", new OuterBagDto { Extra = null }),
                    Is.True);
                var (outerOk, outerLoaded) = await JexSaveManager.LoadAsync<OuterBagDto>("outer_null_bag");
                Assert.That(outerOk, Is.True);
                Assert.That(outerLoaded.Extra, Is.Null);

                File.WriteAllText(mainPath, "null");
                var (rootNullBagOk, rootNullBag) = await JexSaveManager.LoadAsync<JexSaveBag>("bag_slot");
                Assert.That(rootNullBagOk, Is.True);
                Assert.That(rootNullBag.Get("gold", 0), Is.EqualTo(500));
            });

        [UnityTest]
        public IEnumerator ConfigureDoesNotMutateUserSettingsAndPreservesCustomConverterPrecedence() =>
            TaskTestExtensions.Run(async () =>
            {
                var customSettings = new JsonSerializerSettings();
                customSettings.Converters.Add(new CustomVector2Converter());
                JexSaveManager.Configure(_tempDir, customSettings);

                var dto = new UnityTypesDto { Vec2 = new Vector2(5f, 6f), Vec3 = new Vector3(1f, 2f, 3f) };
                Assert.That(await JexSaveManager.SaveAsync("custom", dto), Is.True);
                Assert.That(customSettings.Converters.Count, Is.EqualTo(1));

                var raw = File.ReadAllText(Path.Combine(_tempDir, "custom.json"));
                Assert.That(raw, Does.Contain("\"cx\":105.0"));

                var (ok, loaded) = await JexSaveManager.LoadAsync<UnityTypesDto>("custom");
                Assert.That(ok, Is.True);
                Assert.That(loaded.Vec2, Is.EqualTo(new Vector2(5f, 6f)));
                Assert.That(loaded.Vec3, Is.EqualTo(new Vector3(1f, 2f, 3f)));
                Assert.That(customSettings.Converters.Count, Is.EqualTo(1));
            });

        [UnityTest]
        public IEnumerator RapidConcurrentSavesPreserveFifoOrderAndLastPayloadWins() =>
            TaskTestExtensions.Run(async () =>
            {
                var mainThreadId = Thread.CurrentThread.ManagedThreadId;
                var tasks = new Task<bool>[8];
                for (var i = 1; i <= tasks.Length; i++)
                    tasks[i - 1] = JexSaveManager.SaveAsync("fifo", new SavePayload { Level = i, Name = $"V{i}" });

                var results = await Task.WhenAll(tasks);
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(mainThreadId));
                for (var i = 0; i < results.Length; i++)
                    Assert.That(results[i], Is.True);

                var (ok, loaded) = await JexSaveManager.LoadAsync<SavePayload>("fifo");
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(mainThreadId));
                Assert.That(ok, Is.True);
                Assert.That(loaded.Level, Is.EqualTo(8));
                Assert.That(loaded.Name, Is.EqualTo("V8"));
            });
    }
}
