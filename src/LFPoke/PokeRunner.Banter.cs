using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- the Twins: when one gets really annoyed, the other sometimes chimes in

        private float _banterAt = -999f;

        // What the other twin says when this one gets mad.
        private static readonly Dictionary<CharacterType, (CharacterType who, string key, DialogueExpression e)[]> Banter = new Dictionary<CharacterType, (CharacterType, string, DialogueExpression)[]>
        {
            [CharacterType.BlueTwin] = new[]   // Blue is mad -> Red teases
            {
                (CharacterType.RedTwin, "BLUETWIN_DIALOGUE_ENDGAME_UNFAIR_1_3_R", DialogueExpression.Laugh),        // I love it when she gets all cute and mad~
                (CharacterType.RedTwin, "BLUETWIN_DIALOGUE_ENDGAME_UNFAIR_REACH_1_3_R", DialogueExpression.Smug),   // Ooo~ you really messed up now, tiny
                (CharacterType.RedTwin, "BLUETWIN_DIALOGUE_CRUCIBLE_HUNGRY_4_R", DialogueExpression.Smug),          // I love it when you get like that, Lena~
                (CharacterType.RedTwin, "BLUETWIN_DIALOGUE_EXPLOSION_ATTACK_FIRST_3_R", DialogueExpression.Smug),   // I hope you can survive her lesson
            },
            [CharacterType.RedTwin] = new[]    // Red is mad -> Blue comments
            {
                (CharacterType.BlueTwin, "REDTWIN_DIALOGUE_CRUCIBLE_FULL_4_B", DialogueExpression.NeutralTilt),     // Sigh, never change Anna
                (CharacterType.BlueTwin, "REDTWIN_DIALOGUE_CRUCIBLE_HUNGRY_5_B", DialogueExpression.Smug),          // You are such a spoiled brat
                (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_STATUE_ATTACK_REPEAT_4_B", DialogueExpression.Smug),    // Jeez… sucks to be you little thing
                (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_STATUE_ATTACK_FIRST_3_B", DialogueExpression.Smug),     // Hehehe, this is going to be good~
            },
        };

        // From outside, while her sister has you in her mouth. Key = the one swallowing.
        private static readonly Dictionary<CharacterType, (CharacterType who, string key, DialogueExpression e)[]> GulpWarnTalk = new Dictionary<CharacterType, (CharacterType, string, DialogueExpression)[]>
        {
            [CharacterType.BlueTwin] = new[]
            {
                (CharacterType.RedTwin, "REDTWIN_DIALOGUE_ANGRY_DELAY_ALREADYANGRY_3", DialogueExpression.Smug),        // I actually hope they survive, so I can have my turn
                (CharacterType.RedTwin, "REDTWIN_DIALOGUE_ANGRY_RETURN_ALREADYANGRY_1", DialogueExpression.Frustrated), // I really hate waiting my turn
            },
            [CharacterType.RedTwin] = new[]
            {
                (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_GROW_END_26_4", DialogueExpression.Shocked),         // I mean knock it off Anna!
                (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_HOUSE_DEATH_SUCCESS_4_3", DialogueExpression.Shocked), // You are not helping Anna!
            },
        };
        private static readonly Dictionary<CharacterType, (CharacterType who, string key, DialogueExpression e)[]> GulpKillTalk = new Dictionary<CharacterType, (CharacterType, string, DialogueExpression)[]>
        {
            [CharacterType.BlueTwin] = new[]
            {
                (CharacterType.RedTwin, "BLUETWIN_DIALOGUE_HOUSE_DEATH_SUCCESS_1_R", DialogueExpression.Smug),     // They messed around and found out
                (CharacterType.RedTwin, "BLUETWIN_DIALOGUE_HOUSE_DEATH_FAILURE_3_R", DialogueExpression.Smug),     // They probably wanted it, to be honest
            },
            [CharacterType.RedTwin] = new[]
            {
                (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_IDLE_EXPLOSION_3_1", DialogueExpression.Shocked),     // Oh my gosh…
                (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_ATTACK_STOMP_DEATH_6_4", DialogueExpression.Shocked),       // Solana!
            },
        };

        /// <summary>In the dark of her mouth: the other twin says something from outside (muffling is up to the TTS).</summary>
        private void SisterInTheDark(Giantess g, bool warning)
        {
            if (!_talk.Value || g?.dialogue == null) return;
            if (!(warning ? GulpWarnTalk : GulpKillTalk).TryGetValue(g.dialogue.character, out var lines)) return;
            var other = lines[0].who;
            if (!AllGiantesses().Any(x => x != null && x.dialogue != null && x.dialogue.character == other)) return; if (TdAsleep(other)) return;
            var dm = DialogueManager.Instance; if (dm == null) return;
            var l = lines[UnityEngine.Random.Range(0, lines.Length)];
            dm.AddDialgoue(new DialogueExpressionAndText(l.who, l.e, l.key));
            Log.LogInfo($"[Gulp] {other} from outside: {l.key}");
        }

        /// <summary>A twin just got angrier (serious or mad): now and then her sister adds a line after hers.</summary>
        private void TwinsBanter(Giantess g)
        {
            if (!_twinsBanter.Value || !_talk.Value || g?.dialogue == null) return;
            if (!Banter.TryGetValue(g.dialogue.character, out var lines)) return;
            if (Time.time - _banterAt < _banterCooldown.Value || UnityEngine.Random.value > _banterChance.Value) return;
            var other = lines[0].who;
            if (!AllGiantesses().Any(x => x != null && x.dialogue != null && x.dialogue.character == other)) return; if (TdAsleep(other)) return;
            var dm = DialogueManager.Instance;
            if (dm == null || (!_talkHidden.Value && !DialogueVisible(dm))) return;
            var l = lines[UnityEngine.Random.Range(0, lines.Length)];
            dm.AddDialgoue(new DialogueExpressionAndText(l.who, l.e, l.key));   // queued after her own line
            _banterAt = Time.time;
            Log.LogInfo($"[Banter] {g.dialogue.character} got mad -> {other}: {l.key}");
        }
    }
}
