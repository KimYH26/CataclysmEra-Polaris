using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Polaris
{
    internal sealed class OptionsMenu
    {
        readonly VisualElement overlay, background, capture, vsyncHint;
        readonly VisualElement[] pages;
        readonly Button[] tabs, bindings;
        readonly Button openButton, done, reset;
        readonly ScrollView scroll;
        readonly Label message, captureTitle, captureHelp;
        readonly SliderInt master, effects, radio;
        readonly Toggle vsync;
        readonly DropdownField quality, cap;
        int page, listening=-1, inputFrame=-1;
        bool saveFailed;
        internal bool Open { get; private set; }
        internal bool BlocksInput => Open || inputFrame==Time.frameCount;
        internal VisualElement Root { get; }

        internal OptionsMenu(VisualElement root)
        {
            Root=root;
            overlay=root.Q("options-overlay");
            background=root.Q("panel");
            openButton=root.Q<Button>("open-options");
            done=root.Q<Button>("options-done");
            reset=root.Q<Button>("options-reset");
            capture=root.Q("binding-capture");
            captureTitle=root.Q<Label>("capture-title");
            captureHelp=root.Q<Label>("capture-help");
            message=root.Q<Label>("options-message");
            scroll=root.Q<ScrollView>("options-scroll");
            pages=new[]{root.Q("options-controls"),root.Q("options-audio"),root.Q("options-graphics")};
            tabs=new[]{root.Q<Button>("controls-tab"),root.Q<Button>("audio-tab"),root.Q<Button>("graphics-tab")};
            for(int i=0;i<tabs.Length;i++){int index=i; tabs[i].clicked+=()=>Select(index);}
            bindings=new Button[GameOptions.Defaults.Length];
            for(int i=0;i<bindings.Length;i++)
            {
                int action=i;
                var row=new VisualElement();
                row.AddToClassList("binding-row");
                row.Add(new Label(GameOptions.Defaults[i].label));
                bindings[i]=new Button(()=>Listen(action)){name="bind-"+(GameAction)i};
                row.Add(bindings[i]); pages[0].Add(row);
            }
            master=root.Q<SliderInt>("master-volume");
            effects=root.Q<SliderInt>("effects-volume");
            radio=root.Q<SliderInt>("radio-volume");
            master.RegisterValueChangedCallback(e=>{GameOptions.Current.Values.master=e.newValue; Sound();});
            effects.RegisterValueChangedCallback(e=>{GameOptions.Current.Values.effects=e.newValue; Sound();});
            radio.RegisterValueChangedCallback(e=>{GameOptions.Current.Values.radio=e.newValue; Sound();});
            quality=root.Q<DropdownField>("quality-preset");
            var presets=new List<string>();
            foreach(string name in QualitySettings.names)
                presets.Add(name switch { "Mobile"=>"Low (Mobile)", "PC"=>"Standard (PC)", _=>name });
            quality.choices=presets;
            cap=root.Q<DropdownField>("frame-cap");
            var choices=new List<string>();
            foreach(int value in GameOptions.FrameCaps) choices.Add(value<0 ? "Unlimited" : value+" FPS");
            cap.choices=choices;
            vsync=root.Q<Toggle>("vsync");
            vsyncHint=root.Q("vsync-hint");
            quality.RegisterValueChangedCallback(e=>{GameOptions.Current.Values.quality=quality.choices.IndexOf(e.newValue); GameOptions.Current.GraphicsChanged();});
            cap.RegisterValueChangedCallback(e=>{GameOptions.Current.Values.frameCap=GameOptions.FrameCaps[cap.choices.IndexOf(e.newValue)]; GameOptions.Current.GraphicsChanged();});
            vsync.RegisterValueChangedCallback(e=>{GameOptions.Current.Values.vSync=e.newValue; GameOptions.Current.GraphicsChanged(); Refresh();});
            openButton.clicked+=Show;
            done.clicked+=()=>Close();
            reset.clicked+=()=>{GameOptions.Current.Reset(); Refresh(); message.text="Default settings restored.";};
        }

        void Sound()
        {
            GameOptions.Current.SoundChanged();
            VolumeLabels();
        }

        void VolumeLabels()
        {
            master.label="Master volume   "+master.value+"%";
            effects.label="Sound effects   "+effects.value+"%";
            radio.label="Team radio   "+radio.value+"%";
        }

        void Refresh()
        {
            var d=GameOptions.Current.Values;
            for(int i=0;i<bindings.Length;i++) bindings[i].text=GameOptions.KeyName((GameAction)i);
            master.SetValueWithoutNotify(d.master); effects.SetValueWithoutNotify(d.effects); radio.SetValueWithoutNotify(d.radio);
            VolumeLabels();
            quality.SetValueWithoutNotify(quality.choices[d.quality]);
            cap.SetValueWithoutNotify(cap.choices[Array.IndexOf(GameOptions.FrameCaps,d.frameCap)]);
            vsync.SetValueWithoutNotify(d.vSync);
            cap.SetEnabled(!d.vSync);
            vsyncHint.style.display=d.vSync ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void Select(int index)
        {
            page=index;
            for(int i=0;i<tabs.Length;i++)
            {
                pages[i].style.display=i==page ? DisplayStyle.Flex : DisplayStyle.None;
                tabs[i].EnableInClassList("selected",i==page);
            }
            scroll.scrollOffset=Vector2.zero;
        }

        void Show()
        {
            if(Open) return;
            Open=true;
            saveFailed=false;
            inputFrame=Time.frameCount;
            background.SetEnabled(false);
            overlay.style.display=DisplayStyle.Flex;
            Refresh(); Select(page);
            message.text=GameOptions.Current.Message;
            tabs[page].Focus();
        }

        internal void Close(bool leaving=false)
        {
            if(!Open) return;
            if(!GameOptions.Current.Save() && !leaving)
            {
                saveFailed=true;
                message.text=GameOptions.Current.Message+" Press Esc to return with these session settings.";
                return;
            }
            StopListening();
            Open=false;
            inputFrame=Time.frameCount;
            overlay.style.display=DisplayStyle.None;
            background.SetEnabled(true);
            if(!leaving) openButton.Focus();
        }

        void Listen(int action)
        {
            listening=action;
            inputFrame=Time.frameCount;
            captureTitle.text=GameOptions.Defaults[action].label;
            captureHelp.text="Press a key or mouse button. An occupied key swaps the two actions.";
            capture.style.display=DisplayStyle.Flex;
            scroll.SetEnabled(false); done.SetEnabled(false); reset.SetEnabled(false);
            foreach(var tab in tabs) tab.SetEnabled(false);
            capture.Focus();
        }

        void StopListening()
        {
            capture.style.display=DisplayStyle.None;
            scroll.SetEnabled(true); done.SetEnabled(true); reset.SetEnabled(true);
            foreach(var tab in tabs) tab.SetEnabled(true);
            if(listening>=0) bindings[listening].Focus();
            listening=-1;
        }

        internal bool HandleInput()
        {
            if(inputFrame==Time.frameCount) return true;
            var keys=Keyboard.current;
            if(!Open)
            {
                if(keys==null || !(keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) ||
                    openButton.focusController?.focusedElement!=openButton ||
                    background.resolvedStyle.display==DisplayStyle.None) return false;
                Show();
                return true;
            }
            if(keys!=null && keys.escapeKey.wasPressedThisFrame)
            {
                if(listening>=0) StopListening(); else Close(saveFailed);
                return true;
            }
            if(listening<0) return true;
            int key=GameOptions.NextButton(keys,Mouse.current);
            if(key==0) return true;
            if(!GameOptions.CanBind(key)){captureHelp.text="That key is reserved for menus. Choose another.";return true;}
            GameOptions.Current.Bind((GameAction)listening,key);
            Refresh(); StopListening();
            return true;
        }
    }
}
