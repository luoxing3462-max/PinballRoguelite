using System;
using UnityEngine;

namespace PinballRoguelite
{
    public sealed partial class V4PinballBoard
    {
        private bool splitFrenzyTriggered;
        private float splitFrenzyEnds;
        private bool naturalExitChecked;
        private int lightningPegContacts;
        private int lightningStorms;

        internal Func<V4ShopCard, bool> GetCardEligibility()
        {
            int availablePegs = 0;
            foreach (V4BoardPeg peg in Root.GetComponentsInChildren<V4BoardPeg>())
                availablePegs |= 1 << (int)peg.Kind;
            return card =>
                (string.IsNullOrEmpty(card.requiredPeg) ||
                    (Enum.TryParse(card.requiredPeg, out V4PegKind kind) && (availablePegs & (1 << (int)kind)) != 0)) &&
                (string.IsNullOrEmpty(card.requiredCardId) || runCards.Rank(card.requiredCardId) > 0);
        }

        private bool RollCardChance(V4ShopCard card) => card != null &&
            random.NextDouble() < Mathf.Clamp01(card.chance * runCards.Rank(card.id));

        private void BeginCardShot(V4MarbleState source)
        {
            splitFrenzyTriggered = false;
            splitFrenzyEnds = 0f;
            naturalExitChecked = false;
            lightningPegContacts = 0;
            lightningStorms = 0;

            var twin = runCards.Effect("CARD_02");
            if (twin != null && TryFindVortexDrop(MarbleRadiusForCards(source), out Vector2 drop))
                SpawnCardChild(source, drop, Vector2.down * settings.vortexRecovery.dropSpeed,
                    Mathf.Clamp(twin.amount, .05f, 1f), fromSplit: false);

            CheckSplitFrenzy();
        }

        private float MarbleRadiusForCards(V4MarbleState state)
        {
            float scale = 1f + Mathf.Clamp(CardAmount("CARD_12"), 0f, .15f);
            return state.Marble.GetComponent<CircleCollider2D>().radius * scale / state.CardSizeScale;
        }

        private void SpawnCardChild(V4MarbleState source, Vector2 position, Vector2 impulse, float damageScale,
            bool fromSplit = true)
        {
            if (source.SplitGeneration >= settings.maximumSplitGeneration || RemainingMarbleSlots <= 0) return;

            int originalReservations = reservedSplitSlots;
            reservedSplitSlots++;
            V4MarbleState child;
            try
            {
                child = SpawnMarble(source.Marble.Kind, position, impulse,
                    source.SplitGeneration + 1, source.VortexReturnsUsed);
            }
            finally
            {
                reservedSplitSlots = originalReservations;
            }

            if (child == null) return;
            child.CardDamageScale = damageScale;
            child.WasCreatedBySplit = fromSplit;
            ApplyPlayfieldMarbleCards(child);
            CheckSplitFrenzy();
        }

        internal void ApplyPlayfieldCardsAfterLaunch(V4MarbleState state)
        {
            if (state.Marble.Body.position.x <= LauncherTurnCenter.x)
                ApplyPlayfieldMarbleCards(state);
        }

        private void ApplyPlayfieldMarbleCards(V4MarbleState state)
        {
            state.CardPhysicsApplied = true;
            float gravity = 1f - Mathf.Clamp(CardAmount("CARD_08"), 0f, .55f);
            if (!Mathf.Approximately(gravity, state.CardGravityScale))
            {
                state.Marble.Body.gravityScale *= gravity / state.CardGravityScale;
                state.CardGravityScale = gravity;
            }

            float size = 1f + Mathf.Clamp(CardAmount("CARD_12"), 0f, .15f);
            if (size == state.CardSizeScale || loadedMarbleVisual.sprite == null) return;
            Vector2 originalSize = Vector2.Scale(loadedMarbleVisual.sprite.bounds.size,
                loadedMarbleVisual.transform.localScale);
            state.Marble.SetVisualSprite(loadedMarbleVisual.sprite, originalSize * size);
            state.CardSizeScale = size;
        }

        private void CheckSplitFrenzy()
        {
            var frenzy = runCards.Effect("CARD_06");
            if (frenzy == null || splitFrenzyTriggered) return;

            int simulated = 0;
            foreach (V4MarbleState state in activeMarbles)
                if (state.CanInteractWithBoard && state.Marble.Body.simulated) simulated++;
            if (simulated < Mathf.Max(1, frenzy.threshold)) return;

            splitFrenzyTriggered = true;
            splitFrenzyEnds = Time.time + Mathf.Max(Time.fixedDeltaTime, frenzy.duration);
            foreach (V4MarbleState state in activeMarbles)
                state.HasSplitFrenzy = state.CanInteractWithBoard && state.Marble.Body.simulated;
        }

        private void RecordChargeContact(V4MarbleState state)
        {
            var charge = runCards.Effect("CARD_09");
            if (charge != null && state.CardContacts < Mathf.Max(1, charge.threshold)) state.CardContacts++;
        }

        private void ApplyMarbleCardHit(V4MarbleState state, V4Monster monster)
        {
            float damage = 1f + baseDamageBonus + state.WallDamageBonus;
            var charge = runCards.Effect("CARD_09");
            if (charge != null && state.CardContacts >= Mathf.Max(1, charge.threshold))
            {
                damage += CardAmount(charge.id);
                state.CardContacts = 0;
            }

            var frenzy = runCards.Effect("CARD_06");
            if (frenzy != null && Time.time < splitFrenzyEnds && (state.HasSplitFrenzy || frenzy.affectsLaterMarbles))
                damage += CardAmount(frenzy.id);
            if (state.VortexHitPending)
            {
                damage += CardAmount("CARD_32");
                state.VortexHitPending = false;
            }

            bool firstChildHit = state.SplitGeneration > 0 && !state.ChildHitUsed;
            if (firstChildHit) state.ChildHitUsed = true;
            Vector2 hitDirection = (Vector2)monster.transform.position - state.Marble.Body.position;
            if (firstChildHit && state.WasCreatedBySplit) damage += CardAmount("CARD_05");
            int bonuses = directBonus;
            var kind = monster.ChapterDefinition?.kind ?? (hasBoss && monsters[0] == monster
                ? BattleLevelType.Boss : EliteEncounter ? BattleLevelType.Elite : BattleLevelType.Normal);
            if (kind == BattleLevelType.Boss || kind == BattleLevelType.Elite) bonuses += precisionBonus;
            if (focusBonus > 0)
            {
                int living = 0;
                foreach (var enemy in monsters)
                    if (enemy != null && !enemy.IsDefeated && ++living >= 2) break;
                if (living == 1) bonuses += focusBonus;
            }
            float direct = damage * state.CardDamageScale * (1f + bonuses / 100f);
            if (criticalChance > 0 && criticalRandom.Next(100) < criticalChance)
                direct *= criticalMultiplier / 100f;
            monster.ApplyDamage(direct, hitDirection, 1f + shieldBonus / 100f);
            if (!firstChildHit) return;

            if (RollCardChance(runCards.Effect("CARD_03")))
            {
                Vector2 outward = hitDirection.sqrMagnitude > .0001f ? -hitDirection.normalized : Vector2.up;
                SpawnCardChild(state, state.Marble.Body.position + outward * .08f,
                    outward * settings.splitChildImpulse, state.CardDamageScale);
            }
        }

        internal void OnCardVortexReturn(V4MarbleState state)
        {
            ApplyPlayfieldMarbleCards(state);
            state.VortexHitPending = runCards.Rank("CARD_32") > 0;
            CheckSplitFrenzy();
        }

        internal void OnNaturalMarbleExit()
        {
            if (naturalExitChecked) return;
            naturalExitChecked = true;
            if (RollCardChance(runCards.Effect("CARD_27"))) AddAmmo(CardPoints("CARD_27"));
        }

        internal bool TryBounceFromExit(V4MarbleState state)
        {
            if (state.ExitBounceChecked) return false;
            state.ExitBounceChecked = true;
            if (!RollCardChance(runCards.Effect("CARD_11"))) return false;

            Rigidbody2D body = state.Marble.Body;
            float impulse = Mathf.Max(0f, CardAmount("CARD_11"));
            if (impulse <= 0f) return false;
            body.AddForce(Vector2.up * (Mathf.Max(0f, -body.linearVelocity.y) * body.mass + impulse),
                ForceMode2D.Impulse);
            return true;
        }

        private int RollLuckyKillGold() =>
            RollCardChance(runCards.Effect("CARD_29")) ? CardPoints("CARD_29") : 0;

        private int ApplyExplosionWave(Vector2 center, float damage, out int kills)
        {
            kills = 0;
            int hits = 0;
            if (damage <= 0f) return 0;
            foreach (V4Monster enemy in monsters)
            {
                if (enemy == null || enemy.IsDefeated) continue;
                enemy.ApplyDamage(damage, (Vector2)enemy.transform.position - center);
                if (enemy.IsDefeated) kills++;
                hits++;
            }
            return hits;
        }

        private void ApplyExplosionCardWaves(Vector2 center, int kills)
        {
            ApplyExplosionWave(center, CardAmount("CARD_14"), out _);
            var chain = runCards.Effect("CARD_15");
            if (chain != null)
                for (int i = 0; i < Mathf.Min(kills, Mathf.Max(0, chain.limit)); i++)
                    if (ApplyExplosionWave(center, CardAmount(chain.id), out _) == 0) break;
            if (RollCardChance(runCards.Effect("CARD_16")))
                ApplyExplosionWave(center, CardAmount("CARD_16"), out _);
        }

        private void ApplyExplosionImpulse(Vector2 center)
        {
            var shock = runCards.Effect("CARD_17");
            if (shock == null || shock.limit <= 0 || shock.radius <= 0f) return;
            int affected = 0;
            foreach (V4MarbleState state in activeMarbles)
            {
                if (!state.CanInteractWithBoard || !state.Marble.Body.simulated) continue;
                Rigidbody2D body = state.Marble.Body;
                // Only affect playfield marbles. Root rotation and the launch rail remain independent.
                if (body.position.x > LauncherTurnCenter.x) continue;
                Vector2 offset = body.position - center;
                if (offset.sqrMagnitude > shock.radius * shock.radius) continue;
                body.AddForce((offset.sqrMagnitude > .0001f ? offset.normalized : Vector2.up) * CardAmount(shock.id),
                    ForceMode2D.Impulse);
                if (++affected >= shock.limit) break;
            }
        }

        private void IgniteFromPeg(V4Monster monster, Vector2 center)
        {
            Vector2 direction = (Vector2)monster.transform.position - center;
            var layers = runCards.Effect("CARD_20");
            int oldLayers = monster.BurnLayers;
            IgniteMonster(monster, V4BurnSource.Peg, layers == null ? 1 : Mathf.Max(1, layers.limit));
            monster.ApplyDamage(settings.burnInitialDamage, direction);

            var burst = runCards.Effect("CARD_21");
            if (burst == null || monster.IsDefeated || monster.BurnLayers <= oldLayers ||
                monster.BurnLayers < Mathf.Max(1, burst.threshold) || monster.BurnBursts >= burst.limit) return;
            monster.BurnBursts++;
            monster.ApplyDamage(CardAmount(burst.id), direction);
        }

        private void ApplyLightningHit(V4Monster target, Vector2 source, float damage)
        {
            Vector2 position = target.transform.position;
            elementFeedback.Lightning(source, position);
            target.ApplyDamage(damage, position - source);

            var overload = runCards.Effect("CARD_24");
            if (overload == null || target.IsDefeated || ++target.LightningHits < Mathf.Max(1, overload.threshold)) return;
            target.LightningHits = 0;
            target.ApplyDamage(CardAmount(overload.id), position - source);
        }

        private void ApplyLightningStorm(Vector2 center)
        {
            var storm = runCards.Effect("CARD_25");
            if (storm == null || lightningStorms >= storm.limit ||
                ++lightningPegContacts < Mathf.Max(1, storm.threshold)) return;
            lightningPegContacts = 0;
            lightningStorms++;
            elementFeedback.Ring(center, storm.radius, V4ElementFeedback.Electric);
            foreach (V4Monster target in monsters)
                if (target != null && !target.IsDefeated &&
                    ((Vector2)target.transform.position - center).sqrMagnitude <= storm.radius * storm.radius)
                    ApplyLightningHit(target, center, CardAmount(storm.id));
        }
    }
}
