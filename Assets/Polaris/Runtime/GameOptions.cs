using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Polaris
{
    internal enum GameAction
    {
        Forward, Back, Left, Right, Sprint, Jump, Interact, Fire, Aim, Reload, Pack, Map, Light,
        Compose, Cast, Repeat, Health, Mana, Transmit, Mute, Refill, ResetDrill
    }

    internal sealed class GameOptions
    {
        internal readonly struct Binding
        {
            internal readonly string label;
            internal readonly int button;
            internal Binding(string label, Key key) : this(label,(int)key) {}
            internal Binding(string label, int button) { this.label=label; this.button=button; }
        }

        const int MouseBase = 1000;
        internal static readonly Binding[] Defaults = {
            new("Move forward",Key.W), new("Move back",Key.S), new("Move left",Key.A), new("Move right",Key.D),
            new("Sprint",Key.LeftShift), new("Jump",Key.Space), new("Interact",Key.E),
            new("Fire",MouseBase), new("Aim",MouseBase+1), new("Reload",Key.R),
            new("Backpack",Key.I), new("Map / lobby setup",Key.Tab), new("Flashlight",Key.T),
            new("Spell wheel",Key.Q), new("Cast spell",Key.F), new("Repeat spell",Key.Digit1),
            new("Health tonic",Key.Digit3), new("Mana tonic",Key.Digit2), new("Push to talk",Key.V),
            new("Toggle radio",Key.M), new("Refill practice kit",Key.G), new("Reset drill",Key.Backspace)
        };
        internal static readonly int[] FrameCaps = { -1, 30, 60, 90, 120, 144 };
        static readonly string[] MouseNames = { "LMB","RMB","MMB","Mouse 4","Mouse 5" };

        [Serializable]
        internal sealed class Data
        {
            public int master=100, effects=100, radio=100, quality, frameCap=-1;
            public bool vSync;
            public int[] buttons;
        }

        internal static GameOptions Current { get; private set; }
        internal static float EffectsGain => Current == null ? 1f : Current.Values.effects * .01f;
        internal static volatile float RadioGain = 1f;
        internal Data Values { get; private set; }
        internal string Message { get; private set; } = "";
        readonly string path;
        readonly int defaultQuality;
        bool dirty;
        readonly Dictionary<string,string> keyHints=new();
        internal int BindingRevision { get; private set; }

        GameOptions(string directory)
        {
            path=Path.Combine(directory,"player-options.json");
            defaultQuality=QualitySettings.GetQualityLevel();
#if UNITY_STANDALONE
            // A standalone player can retain the last engine tier independently of our settings file.
            int standard=Array.IndexOf(QualitySettings.names,"PC");
            if(standard>=0) defaultQuality=standard;
#endif
            Values=NewDefaults();
        }

        Data NewDefaults()
        {
            var data=new Data {quality=defaultQuality,buttons=new int[Defaults.Length]};
            for(int i=0;i<Defaults.Length;i++) data.buttons[i]=Defaults[i].button;
            return data;
        }

        internal static void Load(string directory)
        {
            var options=new GameOptions(directory);
            Current=options;
            if(File.Exists(options.path))
            {
                try
                {
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(options.path),options.Values);
                    options.Validate();
                }
                catch(Exception e) when(CampFiles.IsStorageError(e) || e is ArgumentException)
                {
                    options.Values=options.NewDefaults();
                    options.Message="Could not read settings. Defaults are active.";
                }
            }
            options.ApplySound();
            options.ApplyGraphics();
        }

        void Validate()
        {
            var d=Values;
            d.master=Mathf.Clamp(d.master,0,100);
            d.effects=Mathf.Clamp(d.effects,0,100);
            d.radio=Mathf.Clamp(d.radio,0,100);
            d.quality=Mathf.Clamp(d.quality,0,QualitySettings.names.Length-1);
            if(Array.IndexOf(FrameCaps,d.frameCap)<0) d.frameCap=-1;
            bool valid=d.buttons!=null && d.buttons.Length==Defaults.Length;
            for(int i=0;valid && i<d.buttons.Length;i++)
                valid=CanBind(d.buttons[i]) && Array.IndexOf(d.buttons,d.buttons[i])==i;
            if(!valid) d.buttons=NewDefaults().buttons;
            RefreshCustomKeys();
        }

        internal void Reset()
        {
            Values=NewDefaults();
            keyHints.Clear();
            BindingRevision++;
            SoundChanged();
            GraphicsChanged();
        }

        void ApplySound()
        {
            AudioListener.volume=Values.master*.01f;
            RadioGain=Values.radio*.01f;
        }

        void ApplyGraphics()
        {
            if(QualitySettings.GetQualityLevel()!=Values.quality)
                QualitySettings.SetQualityLevel(Values.quality,true);
            QualitySettings.vSyncCount=Values.vSync ? 1 : 0;
            Application.targetFrameRate=Values.frameCap;
        }

        internal void SoundChanged(){dirty=true; ApplySound();}
        internal void GraphicsChanged(){dirty=true; ApplyGraphics();}

        internal bool Save()
        {
            if(!dirty) return true;
            try
            {
                using (CampFiles.Lock(path)) CampFiles.WriteLocked(path,JsonUtility.ToJson(Values));
                dirty=false;
                Message="";
                return true;
            }
            catch(Exception e) when(CampFiles.IsStorageError(e))
            {
                Message="Settings could not be saved. Check storage and try again.";
                return false;
            }
        }

        internal static bool CanBind(int code)
        {
            if(code>=MouseBase && code<MouseBase+MouseNames.Length) return true;
            return code>(int)Key.None && Enum.IsDefined(typeof(Key),code) && code!=(int)Key.Escape &&
                code!=(int)Key.Enter && code!=(int)Key.NumpadEnter && code!=(int)Key.L &&
                (code<=(int)Key.OEM5 || code>=(int)Key.F13);
        }

        internal void Bind(GameAction action,int code)
        {
            if(!CanBind(code)) return;
            int i=(int)action;
            int occupied=Array.IndexOf(Values.buttons,code);
            if(occupied==i) return;
            if(occupied>=0) Values.buttons[occupied]=Values.buttons[i];
            Values.buttons[i]=code;
            dirty=true;
            RefreshCustomKeys();
        }

        void RefreshCustomKeys()
        {
            BindingRevision++;
            keyHints.Clear();
            for(int i=0;i<Defaults.Length;i++)
                if(Values.buttons[i]!=Defaults[i].button)
                    keyHints.Add(ButtonName(Defaults[i].button),ButtonName(Values.buttons[i]));
        }

        static ButtonControl Control(int code,Keyboard keys,Mouse mouse,bool pointerMenu=false)
        {
            if(code<MouseBase) return keys?[(Key)code];
            if(mouse==null || (pointerMenu && (code==MouseBase || code==MouseBase+1))) return null;
            return (code-MouseBase) switch {
                0=>mouse.leftButton,1=>mouse.rightButton,2=>mouse.middleButton,
                3=>mouse.backButton,4=>mouse.forwardButton,_=>null
            };
        }

        internal static int NextButton(Keyboard keys,Mouse mouse)
        {
            if(keys!=null)
                foreach(var key in keys.allKeys) if(key.wasPressedThisFrame) return (int)key.keyCode;
            for(int i=0;i<MouseNames.Length;i++)
                if(Control(MouseBase+i,keys,mouse)?.wasPressedThisFrame==true) return MouseBase+i;
            return 0;
        }

        static int Code(GameAction action) => Current?.Values.buttons[(int)action] ?? Defaults[(int)action].button;
        internal static bool Press(GameAction action,Keyboard keys,Mouse mouse,bool pointerMenu=false) =>
            Control(Code(action),keys,mouse,pointerMenu)?.wasPressedThisFrame==true;
        internal static bool Held(GameAction action,Keyboard keys,Mouse mouse,bool pointerMenu=false) =>
            Control(Code(action),keys,mouse,pointerMenu)?.isPressed==true;

        internal static string ButtonName(int code)
        {
            if(code>=MouseBase) return MouseNames[code-MouseBase];
            if(code>=(int)Key.Digit1 && code<=(int)Key.Digit9) return (code-(int)Key.Digit1+1).ToString();
            if(code==(int)Key.Digit0) return "0";
            if(code==(int)Key.LeftShift) return "Left Shift";
            return ((Key)code).ToString();
        }

        internal static string KeyName(GameAction action) => ButtonName(Code(action));

        // Gameplay prompts use bracketed default keys; menu navigation has its own fixed shortcuts.
        internal static string Hint(string text)
        {
            if(Current==null || Current.keyHints.Count==0 || string.IsNullOrEmpty(text)) return text;
            int start=text.IndexOf('[');
            if(start<0) return text;
            System.Text.StringBuilder result=null;
            int cursor=0;
            while(start>=0)
            {
                int end=text.IndexOf(']',start+1);
                if(end<0) break;
                string key=text.Substring(start+1,end-start-1);
                if(Current.keyHints.TryGetValue(key,out string replacement))
                {
                    result??=new System.Text.StringBuilder(text.Length);
                    result.Append(text,cursor,start+1-cursor).Append(replacement).Append(']');
                    cursor=end+1;
                }
                start=text.IndexOf('[',end+1);
            }
            return result==null ? text : result.Append(text,cursor,text.Length-cursor).ToString();
        }
    }
}
