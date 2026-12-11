using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Polaris.Tests
{
    public sealed class PlayerOptionsTests : IsolatedCampTests
    {
        static void Click(VisualElement root,string name)
        {
            var button=root.Q<Button>(name);
            Assert.IsTrue(button.enabledInHierarchy);
            using var submit=NavigationSubmitEvent.GetPooled();
            submit.target=button;
            button.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator SettingsCaptureApplyAndSurviveReload()
        {
            var settings=InputSystem.settings;
            var routing=settings.editorInputBehaviorInPlayMode;
            var background=settings.backgroundBehavior;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            var mouse=InputSystem.AddDevice<Mouse>();
            int preset=QualitySettings.GetQualityLevel(), sync=QualitySettings.vSyncCount, fps=Application.targetFrameRate;
            float volume=AudioListener.volume;
            try
            {
                settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                yield return SceneManager.LoadSceneAsync("FieldTrial");
                var field=Object.FindAnyObjectByType<FieldTrial>();
                var ui=field.display.GetComponent<UIDocument>().rootVisualElement;
                field.SetSetupOpen(true);
                yield return null;
                ui.Q<Button>("open-options").Focus();
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Enter));
                yield return null; yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                Assert.IsTrue(field.SetupOpen);
                Assert.IsTrue(field.display.Options.Open);
                Click(ui,"bind-Reload");
                yield return null; yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));
                yield return null; yield return null;
                Assert.AreEqual("E",ui.Q<Button>("bind-Reload").text);
                Assert.AreEqual("R",ui.Q<Button>("bind-Interact").text);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return null;
                Click(ui,"bind-Fire");
                yield return null; yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Middle));
                yield return null; yield return null;
                Assert.AreEqual("MMB",ui.Q<Button>("bind-Fire").text);
                InputSystem.QueueStateEvent(mouse,new MouseState());
                Click(ui,"audio-tab");
                ui.Q<SliderInt>("master-volume").value=37;
                ui.Q<SliderInt>("radio-volume").value=21;
                ui.Q<SliderInt>("effects-volume").value=63;
                Assert.AreEqual(.37f,AudioListener.volume,.001f);
                Assert.AreEqual(.21f,GameOptions.RadioGain,.001f);
                Assert.AreEqual(.63f,GameOptions.EffectsGain,.001f);
                Click(ui,"graphics-tab");
                var quality=ui.Q<DropdownField>("quality-preset");
                int selected=(preset+1)%quality.choices.Count;
                quality.value=quality.choices[selected];
                ui.Q<Toggle>("vsync").value=true;
                Assert.AreEqual(1,QualitySettings.vSyncCount);
                Assert.IsFalse(ui.Q<DropdownField>("frame-cap").enabledInHierarchy);
                ui.Q<Toggle>("vsync").value=false;
                ui.Q<DropdownField>("frame-cap").value="60 FPS";
                Assert.AreEqual(60,Application.targetFrameRate);
                Click(ui,"options-done");
                Assert.IsTrue(File.Exists(Path.Combine(directory,"player-options.json")));
                yield return SceneManager.LoadSceneAsync("FieldTrial");
                field=Object.FindAnyObjectByType<FieldTrial>();
                yield return null; yield return null;
                Assert.AreEqual("R",GameOptions.KeyName(GameAction.Interact));
                Assert.AreEqual(.37f,AudioListener.volume,.001f);
                Assert.AreEqual(selected,QualitySettings.GetQualityLevel());
                Assert.AreEqual(60,Application.targetFrameRate);
                field.Deploy();
                yield return null; yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Middle));
                yield return null; yield return null;
                Assert.Less(field.Weapon.Loaded,20);
                InputSystem.QueueStateEvent(mouse,new MouseState());
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));
                yield return null; yield return null;
                Assert.IsTrue(field.Weapon.Reloading);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                GameOptions.Current.Bind(GameAction.Pack,GameOptions.Defaults[(int)GameAction.Fire].button);
                field.SetInventoryOpen(true);
                InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                yield return null; yield return null;
                Assert.IsTrue(field.InventoryOpen,"Clicking in the pack should leave its UI available.");
                InputSystem.QueueStateEvent(mouse,new MouseState());
                field.SetInventoryOpen(false);
                field.SetPaused(true);
                ui=field.display.GetComponent<UIDocument>().rootVisualElement;
                yield return null; yield return null;
                Click(ui,"open-options"); Click(ui,"options-reset"); Click(ui,"options-done");
                Assert.AreEqual("R",GameOptions.KeyName(GameAction.Reload));
                Assert.AreEqual("LMB",GameOptions.KeyName(GameAction.Fire));
                Assert.AreEqual("PC",QualitySettings.names[QualitySettings.GetQualityLevel()]);
                Assert.IsTrue(field.Paused);
            }
            finally
            {
                GameOptions.Current?.Reset();
                QualitySettings.SetQualityLevel(preset,true);
                QualitySettings.vSyncCount=sync; Application.targetFrameRate=fps; AudioListener.volume=volume;
                InputSystem.RemoveDevice(mouse); InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode=routing; settings.backgroundBehavior=background;
            }
        }

        [UnityTest]
        public IEnumerator CarbineNotchAndPostProjectToTheReticleInBothScenes()
        {
            yield return SceneManager.LoadSceneAsync("FieldTrial");
            var field=Object.FindAnyObjectByType<FieldTrial>();
            yield return null;
            CheckSight(field.Hall.Gear,field.explorer.View);
            field.Deploy();
            CheckSight(field.Weapon,field.explorer.View);
        }

        static void CheckSight(FieldCarbine gun,Camera camera)
        {
            var shell=gun.Artwork;
            var mesh=shell.GetComponent<MeshFilter>().sharedMesh;
            var top=mesh.vertices.Where(p=>Mathf.Abs(p.y-.116f)<.0001f).ToArray();
            Vector3 Center(bool front)
            {
                var points=top.Where(p=>(p.z>.3f)==front).ToArray();
                Assert.IsNotEmpty(points);
                var bounds=new Bounds(points[0],Vector3.zero);
                foreach(var point in points) bounds.Encapsulate(point);
                return bounds.center;
            }
            var rear=Center(false); var post=Center(true);
            Assert.Greater(post.z,rear.z);
            gun.Advance(.3f,true,false,false);
            for(int i=0;i<2;i++)
            {
                foreach(var point in new[]{rear,post})
                {
                    var pixel=camera.WorldToScreenPoint(shell.TransformPoint(point));
                    Assert.Greater(pixel.z,camera.nearClipPlane);
                    Assert.Less(Vector2.Distance(pixel,camera.pixelRect.center),.5f);
                }
                gun.Advance(.2f,true,true,false);
            }
            gun.Advance(.3f,false,false,false);
            Assert.Greater(Vector2.Distance(camera.WorldToScreenPoint(shell.TransformPoint(post)),camera.pixelRect.center),5);
        }
    }
}
