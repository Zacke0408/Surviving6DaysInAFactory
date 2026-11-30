using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace S6D.EditorTools
{
    /// <summary>
    /// Tools → Create Monster Animator
    ///
    /// Creates an Animator Controller with:
    ///   parameters  Speed (float), IsChasing (bool), Attack (trigger), Stunned (trigger),
    ///               Grab (bool), Dead (bool), Crawl (bool)
    ///   Locomotion  1D blend tree on Speed: Idle (0) → Walk (1.5) → Run (5)
    ///   Crawl       1D blend tree on Speed: CrawlIdle (0) → Crawl (1.5) → fast Crawl (5)
    ///               Locomotion ⇄ Crawl on the Crawl bool (the game sets it when the monster is inside a vent)
    ///   Attack      from Any State on the Attack trigger, back to Locomotion when the clip is done
    ///   Stunned     from Any State on the Stunned trigger, back to Locomotion when the clip is done
    ///   Grab        from Any State while Grab is true (holding the player), back when it turns false
    ///   Dead        from Any State when Dead is true - final, nothing leaves it
    ///
    /// Tip: first select the monster's animation files (or the folder they are in) in the Project window.
    /// Clips are matched by name (idle / walk / run / crawl / attack / stun / grab / death...) and placed automatically.
    /// If a GameObject or prefab with an Animator is selected, the new controller is assigned to it as well.
    /// The game sets these parameters itself (Rig.cs), so nothing else needs to be connected.
    /// </summary>
    public static class MonsterAnimatorCreator
    {
        const float WalkSpeed = 1.5f, RunSpeed = 5f;

        static readonly string[] IdleWords = { "idle", "breath", "stand" };
        static readonly string[] WalkWords = { "walk" };
        static readonly string[] RunWords = { "run", "sprint", "chase", "charge" };
        static readonly string[] CrawlIdleWords = { "crawl idle", "crawling idle", "crouch idle", "crouching idle", "crouch_idle", "crawl_idle" };
        static readonly string[] CrawlWords = { "crawl", "crouch walk", "crouched walk", "crouching walk", "crouch" };
        static readonly string[] AttackWords = { "attack", "stab", "punch", "swipe", "slash", "bite", "strike", "melee" };
        static readonly string[] StunWords = { "stun", "dizzy", "stagger", "gethit", "get hit", "hurt", "hit reaction", "hitreaction", "react", "knock", "damage" };
        static readonly string[] GrabWords = { "strangling", "grab", "grapple", "choke", "strangle", "seize", "hold" };
        static readonly string[] DeadWords = { "death", "dying", "die", "dead" };
        static readonly string[] IdleExclude = { "crawl", "crouch", "to", "knife", "pistol", "rifle" };
        static readonly string[] GrabExclude = { "being", "rifle", "item" };
        static readonly string[] MoveExclude = { "idle", "crawl", "crouch" };
        static readonly string[] CrawlExclude = { "idle" };

        class Found
        {
            public AnimationClip idle, walk, run, crawlIdle, crawl, attack, stunned, grab, dead, sit, getUp;
        }

        static readonly string[] SitWords = { "sitting idle", "sit idle", "sitting", "sit", "seated" };
        static readonly string[] GetUpWords = { "getting up", "get up", "stand up", "standing up" };

        [MenuItem("Tools/Create Monster Animator")]
        public static void Create()
        {
            string folder = TargetFolder();
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/MonsterAnimator.controller");
            var ctrl = Build(SelectedPaths(), path, out var f);
            string assigned = AssignToSelection(ctrl);
            Report(path, f, assigned);
            Selection.activeObject = ctrl;
            EditorGUIUtility.PingObject(ctrl);
        }

        /// <summary>Builds (or rebuilds) a controller at <paramref name="path"/> from the clips in the given assets/folders.</summary>
        public static AnimatorController Build(IEnumerable<string> sources, string path) => Build(sources, path, out _);

        static AnimatorController Build(IEnumerable<string> sources, string path, out Found f)
        {
            var src = sources.ToList();
            // Looping clips must loop, otherwise the monster freezes after one cycle.
            var f0 = Match(FindClips(src));
            foreach (var c in new[] { f0.idle, f0.walk, f0.run, f0.crawlIdle, f0.crawl, f0.grab }) SetLoop(c, true);
            SetLoop(f0.dead, false); // a death must stay down, not get up and die again
            f = Match(FindClips(src)); // re-read: changing loop settings can reimport the files

            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);

            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("IsChasing", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Stunned", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Grab", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Crawl", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Sit", AnimatorControllerParameterType.Bool);

            var sm = ctrl.layers[0].stateMachine;
            sm.entryPosition = new Vector3(40, 140, 0);
            sm.anyStatePosition = new Vector3(40, 320, 0);
            sm.exitPosition = new Vector3(900, 140, 0);

            // ---- Locomotion: Idle → Walk → Run, driven by Speed
            var move = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(f.idle, 0f);
            tree.AddChild(f.walk, WalkSpeed);
            tree.AddChild(f.run, RunSpeed);
            sm.defaultState = move;
            SetPos(sm, move, new Vector3(320, 140, 0));

            // ---- Crawl (in the vents). Without crawl clips it falls back to walking, so nothing T-poses.
            var crawl = ctrl.CreateBlendTreeInController("Crawl", out BlendTree crawlTree, 0);
            crawlTree.blendType = BlendTreeType.Simple1D;
            crawlTree.blendParameter = "Speed";
            crawlTree.useAutomaticThresholds = false;
            var crawlMove = f.crawl ?? f.walk;
            crawlTree.AddChild(f.crawlIdle ?? f.crawl ?? f.idle, 0f);
            crawlTree.AddChild(crawlMove, WalkSpeed);
            crawlTree.AddChild(crawlMove, RunSpeed);
            var kids = crawlTree.children;
            kids[0].timeScale = f.crawlIdle == null && f.crawl != null ? 0.15f : 1f; // no crawl-idle clip: barely moving crawl
            kids[2].timeScale = 2f;                                                  // fast crawl = same clip, twice the speed
            crawlTree.children = kids;
            SetPos(sm, crawl, new Vector3(620, 140, 0));

            var toCrawl = move.AddTransition(crawl);
            toCrawl.AddCondition(AnimatorConditionMode.If, 0f, "Crawl");
            toCrawl.hasExitTime = false;
            toCrawl.duration = 0.2f;
            var fromCrawl = crawl.AddTransition(move);
            fromCrawl.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crawl");
            fromCrawl.hasExitTime = false;
            fromCrawl.duration = 0.2f;

            // ---- Dead: first and final. Everything else is blocked while Dead is true.
            var dead = sm.AddState("Dead", new Vector3(320, 480, 0));
            dead.motion = f.dead;
            if (f.dead == null && f.getUp != null)
            {
                // no death clip: "Getting Up" starts lying on the floor - hold its first frame
                dead.motion = f.getUp;
                dead.speed = 0f;
            }
            var toDead = sm.AddAnyStateTransition(dead);
            toDead.AddCondition(AnimatorConditionMode.If, 0f, "Dead");
            toDead.hasExitTime = false;
            toDead.duration = 0.1f;
            toDead.canTransitionToSelf = false;

            // ---- Grab: holds the player as long as Grab is true
            var grab = sm.AddState("Grab", new Vector3(620, 320, 0));
            grab.motion = f.grab ?? f.attack;
            var toGrab = sm.AddAnyStateTransition(grab);
            toGrab.AddCondition(AnimatorConditionMode.If, 0f, "Grab");
            toGrab.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            toGrab.hasExitTime = false;
            toGrab.duration = 0.1f;
            toGrab.canTransitionToSelf = false;
            var grabBack = grab.AddTransition(move);
            grabBack.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grab");
            grabBack.hasExitTime = false;
            grabBack.duration = 0.2f;

            // ---- Sit (slumped broken robots, survivors waiting): a sitting clip, or crouching as a stand-in
            var sitClip = f.sit ?? f.crawlIdle;
            if (sitClip != null)
            {
                var sit = sm.AddState("Sit", new Vector3(620, 480, 0));
                sit.motion = sitClip;
                var toSit = sm.AddAnyStateTransition(sit);
                toSit.AddCondition(AnimatorConditionMode.If, 0f, "Sit");
                toSit.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
                toSit.hasExitTime = false;
                toSit.duration = 0.2f;
                toSit.canTransitionToSelf = false;
                var sitBack = sit.AddTransition(move);
                sitBack.AddCondition(AnimatorConditionMode.IfNot, 0f, "Sit");
                sitBack.hasExitTime = false;
                sitBack.duration = 0.3f;
            }

            // ---- Stunned (before Attack so it wins if both fire in the same frame)
            var stunned = sm.AddState("Stunned", new Vector3(320, 320, 0));
            stunned.motion = f.stunned;
            OneShot(sm, stunned, move, "Stunned");

            // ---- Attack
            var attack = sm.AddState("Attack", new Vector3(320, -40, 0));
            attack.motion = f.attack;
            OneShot(sm, attack, move, "Attack");

            AssetDatabase.SaveAssets();
            return ctrl;
        }

        /// <summary>Any State → state on a trigger (not while dead); back to Locomotion when the clip has finished.</summary>
        static void OneShot(AnimatorStateMachine sm, AnimatorState state, AnimatorState back, string trigger)
        {
            var enter = sm.AddAnyStateTransition(state);
            enter.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            enter.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            enter.hasExitTime = false;
            enter.duration = 0.1f;
            enter.canTransitionToSelf = false;

            var exit = state.AddTransition(back);
            exit.hasExitTime = true;
            exit.exitTime = 0.9f;   // start blending back just before the clip ends
            exit.duration = 0.15f;
        }

        static void SetPos(AnimatorStateMachine sm, AnimatorState s, Vector3 pos)
        {
            var states = sm.states;
            for (int i = 0; i < states.Length; i++)
                if (states[i].state == s) states[i].position = pos;
            sm.states = states;
        }

        // ---------------------------------------------------------------- clips

        static Found Match(List<(string key, AnimationClip clip)> clips)
        {
            return new Found
            {
                idle = Pick(clips, IdleWords, IdleExclude),
                walk = Pick(clips, WalkWords, MoveExclude),
                run = Pick(clips, RunWords, MoveExclude),
                crawlIdle = Pick(clips, CrawlIdleWords),
                crawl = Pick(clips, CrawlWords, CrawlExclude),
                attack = Pick(clips, AttackWords),
                stunned = Pick(clips, StunWords),
                grab = Pick(clips, GrabWords, GrabExclude),
                dead = Pick(clips, DeadWords),
                sit = Pick(clips, SitWords, new[] { "to", "stand" }),
                getUp = Pick(clips, GetUpWords),
            };
        }

        /// <summary>All animation clips in the selected assets/folders, keyed by "file name + clip name".</summary>
        static IEnumerable<string> SelectedPaths() =>
            Selection.objects.Select(AssetDatabase.GetAssetPath).Where(p => !string.IsNullOrEmpty(p)).ToList();

        static List<(string key, AnimationClip clip)> FindClips(IEnumerable<string> sources)
        {
            var result = new List<(string, AnimationClip)>();
            var paths = new HashSet<string>();
            foreach (var p in sources)
            {
                if (AssetDatabase.IsValidFolder(p))
                {
                    foreach (var g in AssetDatabase.FindAssets("t:AnimationClip", new[] { p })) paths.Add(AssetDatabase.GUIDToAssetPath(g));
                    foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { p })) paths.Add(AssetDatabase.GUIDToAssetPath(g));
                }
                else paths.Add(p);
            }
            foreach (var p in paths.OrderBy(x => x))
            {
                string file = Path.GetFileNameWithoutExtension(p);
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath(p))
                    if (a is AnimationClip c && !c.name.StartsWith("__preview__"))
                        result.Add(((file + " " + c.name).ToLowerInvariant().Replace('_', ' ').Replace('-', ' '), c));
            }
            return result;
        }

        static AnimationClip Pick(List<(string key, AnimationClip clip)> clips, string[] words, string[] exclude = null)
        {
            // first matching word wins; among its matches the shortest name ("Idle" before "Action Idle To Standing Idle")
            foreach (var w in words)
            {
                string ww = w.Replace('_', ' ');
                var best = clips.Where(k => Word(k.key, ww) && (exclude == null || !exclude.Any(x => Word(k.key, x))))
                                .OrderBy(k => k.key.Length).FirstOrDefault();
                if (best.clip != null) return best.clip;
            }
            return null;
        }

        /// <summary>"crawl" matches "Crawling", but "die" does not match "Soldier".</summary>
        static bool Word(string key, string w) => Regex.IsMatch(key, @"\b" + Regex.Escape(w));

        static void SetLoop(AnimationClip c, bool loop)
        {
            if (c == null) return;
            string p = AssetDatabase.GetAssetPath(c);
            if (AssetImporter.GetAtPath(p) is ModelImporter mi)
            {
                var anims = mi.clipAnimations;
                if (anims == null || anims.Length == 0) anims = mi.defaultClipAnimations;
                bool changed = false;
                for (int i = 0; i < anims.Length; i++)
                    if ((anims[i].name == c.name || anims[i].takeName == c.name) && anims[i].loopTime != loop)
                    {
                        anims[i].loopTime = loop;
                        changed = true;
                    }
                if (changed) { mi.clipAnimations = anims; mi.SaveAndReimport(); }
            }
            else
            {
                var s = AnimationUtility.GetAnimationClipSettings(c);
                if (s.loopTime != loop)
                {
                    s.loopTime = loop;
                    AnimationUtility.SetAnimationClipSettings(c, s);
                    EditorUtility.SetDirty(c);
                }
            }
        }

        // ---------------------------------------------------------------- helpers

        static string TargetFolder()
        {
            foreach (var o in Selection.objects)
            {
                string p = AssetDatabase.GetAssetPath(o);
                if (string.IsNullOrEmpty(p)) continue;
                if (AssetDatabase.IsValidFolder(p)) return p;
                return Path.GetDirectoryName(p).Replace('\\', '/');
            }
            if (!AssetDatabase.IsValidFolder("Assets/Animations")) AssetDatabase.CreateFolder("Assets", "Animations");
            return "Assets/Animations";
        }

        static string AssignToSelection(AnimatorController ctrl)
        {
            var names = new List<string>();
            foreach (var go in Selection.gameObjects)
            {
                var an = go.GetComponentInChildren<Animator>(true);
                if (an == null) continue;
                if (PrefabUtility.IsPartOfModelPrefab(an) && PrefabUtility.IsPartOfPrefabAsset(an)) continue; // a raw .fbx can't be edited
                Undo.RecordObject(an, "Assign Monster Animator");
                an.runtimeAnimatorController = ctrl;
                EditorUtility.SetDirty(an);
                names.Add(go.name);
            }
            if (names.Count > 0) AssetDatabase.SaveAssets();
            return string.Join(", ", names);
        }

        static void Report(string path, Found f, string assigned)
        {
            string N(Motion m, string fallback = null) => m != null ? m.name : fallback ?? "<empty - drag a clip in>";
            var lines = new[]
            {
                "Monster Animator created: " + path,
                "  Idle:       " + N(f.idle),
                "  Walk:       " + N(f.walk),
                "  Run:        " + N(f.run),
                "  Crawl:      " + N(f.crawl, f.walk != null ? "<none - uses Walk>" : null),
                "  Crawl idle: " + N(f.crawlIdle, f.crawl != null ? "<none - uses slow Crawl>" : f.idle != null ? "<none - uses Idle>" : null),
                "  Attack:     " + N(f.attack),
                "  Stunned:    " + N(f.stunned),
                "  Grab:       " + N(f.grab, f.attack != null ? "<none - uses Attack>" : null),
                "  Dead:       " + N(f.dead),
            };
            string msg = string.Join("\n", lines) + (assigned.Length > 0 ? "\n  Assigned to: " + assigned : "");
            Debug.Log(msg);
            if (new[] { f.idle, f.walk, f.run, f.attack, f.stunned, f.dead }.Any(m => m == null))
                EditorUtility.DisplayDialog("Monster Animator",
                    msg + "\n\nSome animations were not found. Open the controller (double-click) and drag clips into the empty slots, " +
                    "or select the animation files first and run Tools → Create Monster Animator again.", "OK");
        }
    }
}
