using System;
using System.Numerics;
using AsyncAwaitBestPractices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using ECommons;
using ECommons.Hooks;
using ECommons.MathHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Network;
using RaidsRewritten.Scripts;
using RaidsRewritten.Scripts.Attacks;
using RaidsRewritten.Scripts.Attacks.Omens;
using RaidsRewritten.Scripts.Components;
using RaidsRewritten.Scripts.Conditions;
using RaidsRewritten.Scripts.Models;
using RaidsRewritten.Spawn;
using RaidsRewritten.Utility;

namespace RaidsRewritten.UI.View;

public partial class MainWindow
{
    private int debugModelCharaId = 292;
    private Entity debugSpawnedModel = default;
    private string debugVfxPath = "vfx/lockon/eff/target_ae_s6k1.avfx";
    private Entity debugSpawnedVfx = default;
    private Vector3 debugVfxScale = Vector3.One;
    private bool debugVfxScaleEqualized = true;
    private bool debugVfxUseAlternateModel = false;
    private string debugSfxPath = "sound/vfx/monster6/SE_Vfx_Monster_OIIIBOSS3_TrapAE_penalty_c.scd";

    private void DebugSpawnModel()
    {
        var player = this.dalamud.ObjectTable.LocalPlayer;
        if (player == null) { return; }
        if (debugSpawnedModel.IsValid()) debugSpawnedModel.Destruct();
        debugSpawnedModel = World.Entity()
            .Set(new Model(debugModelCharaId))
            .Set(new Position(player.Position))
            .Set(new Rotation(player.Rotation))
            .Set(new Scale())
            .Set(new UniformScale(1f))
            .Set(new TimelineBase(0))
            .Add<Attack>();
    }

    private static void SameLineIfFits(string nextLabel)
    {
        var style = ImGui.GetStyle();
        var displayLabel = nextLabel.Contains("##") ? nextLabel[..nextLabel.IndexOf("##")] : nextLabel;
        var nextWidth = ImGui.CalcTextSize(displayLabel).X + style.FramePadding.X * 2;
        var maxWidth = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;
        var scrollbarVisible = ImGui.GetScrollMaxY() > 0.0f;
        if (!scrollbarVisible)
        {
            maxWidth -= style.ScrollbarSize;
        }
        if (ImGui.GetItemRectMax().X + style.ItemSpacing.X + nextWidth < maxWidth)
            ImGui.SameLine();
    }

    private void DrawDebugTab()
    {
        using var debugTab = ImRaii.TabItem("Debug");
        if (!debugTab) return;

        var debug = false;
#if DEBUG
        debug = true;
#endif

        if (debug)
        {
            bool punishmentImmunity = configuration.PunishmentImmunity;
            if (ImGui.Checkbox("Punishment Immunity", ref punishmentImmunity))
            {
                configuration.PunishmentImmunity = punishmentImmunity;
                configuration.Save();
            }
        }

        if (ImGui.Button("Clear All Attacks"))
        {
            this.Stage.DeleteWith<Attack>();
        }
        if (debug)
        {
            SameLineIfFits("Clear All Statuses");
            if (ImGui.Button("Clear All Statuses"))
            {
                this.Stage.DeleteWith<Condition.Component>();
            }
            SameLineIfFits("Clear All Models");
            if (ImGui.Button("Clear All Models"))
            {
                this.Stage.DeleteWith<Model>();
                this.Stage.DeleteWith<Prop>();
            }
        }

        if (ImGui.Button("Print Player Data"))
        {
            var player = this.dalamud.ObjectTable.LocalPlayer;
            if (player != null)
            {
                this.logger.Info($"Player position:{player.Position}, rotation:{player.Rotation}, address:0x{player.Address:X}, entityId:0x{player.EntityId:X}, gameObjectId:0x{player.GameObjectId:X}, contentId:{dalamud.PlayerState.ContentId}");
            }
        }
        SameLineIfFits("Print Target Data");
        if (ImGui.Button("Print Target Data"))
        {
            var player = this.dalamud.ObjectTable.LocalPlayer;
            if (player != null && player.TargetObject != null)
            {
                var target = player.TargetObject;
                this.logger.Info($"Target position:{target.Position}, rotation:{target.Rotation}, address:0x{target.Address:X}, entityId:0x{target.EntityId:X}, gameObjectId:0x{target.GameObjectId:X}, baseId:0x{target.BaseId:X}");
            }
        }
        SameLineIfFits("Print Map Data");
        if (ImGui.Button("Print Map Data"))
        {
            this.logger.Info($"Current territory ID:{dalamud.ClientState.TerritoryType}");
        }
        SameLineIfFits("Print Weather/Time Data");
        if (ImGui.Button("Print Weather/Time Data"))
        {
            unsafe
            {
                var weatherManager = WeatherManager.Instance();
                var framework = Framework.Instance();
                if (weatherManager != null && framework != null)
                {
                    var weather = weatherManager->GetCurrentWeather();
                    var et = framework->ClientTime.GetEorzeaTimeOfDay();
                    this.logger.Info($"Weather: {weather}, Eorzea Time: {et}");
                }
            }
        }

        if (ImGui.CollapsingHeader("Fake Statuses"))
        {
            ImGui.Text("Apply to self");
            if (ImGui.Button("Bind"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Bind.ApplyToTarget(e, 3.0f);
                });
            }
            SameLineIfFits("Knockback");
            if (ImGui.Button("Knockback"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    var angle = random.NextSingle() * 2 * MathF.PI;
                    var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                    Knockback.ApplyToTarget(e, direction, 2.0f, true);
                });
            }
            SameLineIfFits("Stun");
            if (ImGui.Button("Stun"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Stun.ApplyToTarget(e, 3.0f);
                });
            }
            SameLineIfFits("Paralysis");
            if (ImGui.Button("Paralysis"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Paralysis.ApplyToTarget(e, 5.0f, 3.0f, 1.0f);
                });
            }
            SameLineIfFits("Pacify");
            if (ImGui.Button("Pacify"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Pacify.ApplyToTarget(e, 5.0f);
                });
            }
            SameLineIfFits("Sleep");
            if (ImGui.Button("Sleep"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Sleep.ApplyToTarget(e, 3.0f);
                });
            }
            SameLineIfFits("Hysteria");
            if (ImGui.Button("Hysteria"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Hysteria.ApplyToTarget(e, 8.0f, 3.0f);
                });
            }
            SameLineIfFits("Heavy");
            if (ImGui.Button("Heavy"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Heavy.ApplyToTarget(e, 5.0f);
                });
            }
            SameLineIfFits("Epic Hero");
            if (ImGui.Button("Epic Hero"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    EpicHero.ApplyToTarget(e);
                });
            }
            SameLineIfFits("Fated Hero");
            if (ImGui.Button("Fated Hero"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    FatedHero.ApplyToTarget(e);
                });
            }
            SameLineIfFits("Flattened");
            if (ImGui.Button("Flattened"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Flattened.ApplyToTarget(e, 3.0f);
                });
            }
            SameLineIfFits("Damage Down");
            if (ImGui.Button("Damage Down"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    DamageDown.ApplyToTarget(e, 5.0f);
                });
            }
            SameLineIfFits("Hallucinating");
            if (ImGui.Button("Hallucinating"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Hallucinating.ApplyToTarget(e, pc.PlayerCharacter?.GetContentId() ?? 1, Transfiguration.Model.Shanoa, 5.0f);
                });
            }
            SameLineIfFits("Heavy (e)");
            if (ImGui.Button("Heavy (e)"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Heavy.ApplyToTarget(e, 5.0f, true);
                });
            }
            SameLineIfFits("Bind (∞)");
            if (ImGui.Button("Bind (∞)"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Bind.ApplyToTarget(e, float.PositiveInfinity);
                });
            }

            if (ImGui.Button("Blind"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Blind.ApplyToTarget(e, 5.0f);
                });
            }
            SameLineIfFits("T (Shanoa)");
            if (ImGui.Button("T (Shanoa)"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    Transfiguration.ApplyToTarget(e, Transfiguration.Model.Shanoa, 5.0f);
                });
            }
            if (debug)
            {
                SameLineIfFits("T (Gorilla)");
                if (ImGui.Button("T (Gorilla)"))
                {
                    commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                    {
                        Transfiguration.ApplyToTarget(e, Transfiguration.Model.Gorilla, float.PositiveInfinity);
                    });
                }
                SameLineIfFits("T (Bird)");
                if (ImGui.Button("T (Bird)"))
                {
                    commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                    {
                        Transfiguration.ApplyToTarget(e, Transfiguration.Model.Bird, float.PositiveInfinity);
                    });
                }
            }

            ImGui.Text("Apply to random party member");
            if (ImGui.Button("Bind##BindOther"))
            {
                var targetCount = commonQueries.AllOtherPlayersQuery.Count();
                var r = random.Next(targetCount);
                commonQueries.AllOtherPlayersQuery.Each((Iter it, int i, ref Player.Component pc) =>
                {
                    if (i == r)
                    {
                        Bind.ApplyToTarget(it.Entity(i), 3.0f);
                    }
                });
            }
        }

        if (ImGui.CollapsingHeader("Test Omens"))
        {
            if (ImGui.Button("Circle Omen"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<CircleOmen>(out var circle))
                    {
                        circle.Set(new Position(player.Position));
                        circle.Set(new Rotation(player.Rotation));
                        circle.Set(new Scale(Vector3.One));
                    }
                }
            }
            SameLineIfFits("Fan Omen");
            if (ImGui.Button("Fan Omen"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<Fan90Omen>(out var fan))
                    {
                        fan.Set(new Position(player.Position));
                        fan.Set(new Rotation(player.Rotation));
                        fan.Set(new Scale(Vector3.One));
                    }
                }
            }
            SameLineIfFits("Rect Omen");
            if (ImGui.Button("Rect Omen"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<RectangleOmen>(out var rect))
                    {
                        rect.Set(new Position(player.Position));
                        rect.Set(new Rotation(player.Rotation));
                        rect.Set(new Scale(Vector3.One));
                    }
                }
            }
            SameLineIfFits("Line Omen");
            if (ImGui.Button("Line Omen"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<LineOmen>(out var line))
                    {
                        line.Set(new Position(player.Position));
                        line.Set(new Rotation(player.Rotation));
                        line.Set(new Scale(Vector3.One));
                    }
                }
            }
            SameLineIfFits("Star Omen");
            if (ImGui.Button("Star Omen"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<ShortStarOmen>(out var star))
                    {
                        star.Set(new Position(player.Position));
                        star.Set(new Rotation(player.Rotation));
                        star.Set(new Scale(ShortStarOmen.ScaleMultiplier * Vector3.One));
                    }
                }
            }
            SameLineIfFits("One Third Donut Omen");
            if (ImGui.Button("One Third Donut Omen"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<OneThirdDonutOmen>(out var donut))
                    {
                        donut.Set(new Position(player.Position));
                        donut.Set(new Rotation(player.Rotation));
                        donut.Set(new Scale(Vector3.One));
                    }
                }
            }
            SameLineIfFits("Knockback Omen");
            if (ImGui.Button("Knockback Omen"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<KnockbackOmen>(out var kb))
                    {
                        kb.Set(new Position(player.Position));
                        kb.Set(new Rotation(player.Rotation));
                        kb.Set(new Scale(Vector3.One));
                    }
                }
            }
            SameLineIfFits("Rotating Lockon");
            if (ImGui.Button("Rotating Lockon"))
            {
                commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                {
                    if (pc.PlayerCharacter != null && this.entityManager.TryCreateEntity<RotatingLockOnOmen>(out var o))
                    {
                        o.Set(new RotatingLockOnOmen.Component(random.Next(2) == 0 ? RotatingLockOnOmen.Direction.Clockwise : RotatingLockOnOmen.Direction.Counterclockwise,
                            pc.PlayerCharacter));
                    }
                });
            }

            if (ImGui.Button("Place Trap"))
            {
                var placeEntity = World.Entity()
                    .Set(new PlaceMechanicWithMouse(3));
                World.Entity()
                    .Set(new StaticVfx("bg/ex3/01_nvt_n4/common/vfx/eff/b2155trp01_o.avfx"))
                    .ChildOf(placeEntity);
            }

            var nisiTowers = new[] { "Nisi Tower α", "Nisi Tower β", "Nisi Tower γ", "Nisi Tower δ" };
            for (var i = 0; i < nisiTowers.Length; i++)
            {
                if (i != 0)
                {
                    SameLineIfFits(nisiTowers[i]);
                }
                if (ImGui.Button(nisiTowers[i]))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<NisiTowerOmen>(out var tower))
                        {
                            tower.Set(new Position(player.Position));
                            tower.Set(new Rotation(player.Rotation));
                            tower.Set(new Scale(Vector3.One));
                            tower.Set(new NisiTowerOmen.Component((NisiTowerOmen.Nisi)(i + 1)));
                            tower.Add<NisiTowerOmen.UseLocalPlayerPosition>();
                        }
                    }
                }
            }
        }

        if (ImGui.CollapsingHeader("Test Attacks (Local)"))
        {
            if (ImGui.Button("Spawn Twister"))
            {
                var player = this.dalamud.ObjectTable.LocalPlayer;
                if (player != null)
                {
                    if (this.entityManager.TryCreateEntity<Twister>(out var twister))
                    {
                        twister.Set(new Position(player.Position));
                        twister.Set(new Rotation(player.Rotation));
                    }
                }
            }

            if (debug)
            {
                SameLineIfFits("Spawn Ball");
                if (ImGui.Button("Spawn Ball"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<RollingBall>(out var ball))
                        {
                            ball.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation))
                                .Set(new RollingBall.Movement(MathUtilities.RotationToUnitVector(player.Rotation)))
                                .Set(new RollingBall.CircleArena(player.Position.ToVector2(), 10.0f));
                            //.Set(new RollingBall.ShowOmen());
                        }
                    }
                }
                SameLineIfFits("LightningCorridor");
                if (ImGui.Button("LightningCorridor"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<LightningCorridor>(out var attack))
                        {
                            attack.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }

                if (ImGui.Button("Exaflare"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Exaflare>(out var exaflare))
                        {
                            exaflare.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }
                SameLineIfFits("Row of Exaflares");
                if (ImGui.Button("Row of Exaflares"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<ExaflareRow>(out var exaflare))
                        {
                            exaflare.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }

                if (ImGui.Button("Jumpwave"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<JumpableShockwave>(out var jumpwave))
                        {
                            jumpwave.Set(new Position(player.Position + 0.0f * Vector3.UnitX))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }

                if (ImGui.Button("Dreadknight"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Dreadknight>(out var dreadknight))
                        {
                            dreadknight.Set(new Position(player.Position));
                        }
                    }
                }
                SameLineIfFits("Dreadknight With Tether");
                if (ImGui.Button("Dreadknight With Tether"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Dreadknight>(out var dreadknight))
                        {
                            dreadknight.Set(new Position(player.Position));
                            Dreadknight.ApplyTarget(dreadknight, player);
                            DelayedAction.Create(dreadknight.CsWorld(), () =>
                            {
                                Stun.ApplyToTarget(dreadknight, 1f);
                            }, 4f).ChildOf(dreadknight);
                            DelayedAction.Create(dreadknight.CsWorld(), () =>
                            {
                                Bind.ApplyToTarget(dreadknight, 3f);
                            }, 6f).ChildOf(dreadknight);
                            DelayedAction.Create(dreadknight.CsWorld(), () =>
                            {
                                Dreadknight.RemoveCancellableCC(dreadknight);
                            }, 7f).ChildOf(dreadknight);
                            DelayedAction.Create(dreadknight.CsWorld(), () =>
                            {
                                Sleep.ApplyToTarget(dreadknight, 1f);
                            }, 8f).ChildOf(dreadknight);
                            DelayedAction.Create(dreadknight.CsWorld(), () =>
                            {
                                Heavy.ApplyToTarget(dreadknight, 5f);
                                Dreadknight.SetTemporaryRelativeSpeed(dreadknight, .1f);
                            }, 10f).ChildOf(dreadknight);
                            DelayedAction.Create(dreadknight.CsWorld(), () =>
                            {
                                dreadknight.DestructChildEntity<Heavy.Component>();
                            }, 12f).ChildOf(dreadknight);
                        }
                    }
                }

                if (ImGui.Button("ADS"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<ADS>(out var ads))
                        {
                            var originalPosition = player.Position;
                            ads.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                            DelayedAction.Create(ads.CsWorld(), () =>
                            {
                                var player = this.dalamud.ObjectTable.LocalPlayer;
                                if (player != null)
                                {
                                    ADS.CastLineAoe(ads, MathUtilities.GetAbsoluteAngleFromSourceToTarget(originalPosition, player.Position));
                                }
                            }, 3f).ChildOf(ads);
                            DelayedAction.Create(ads.CsWorld(), () =>
                            {
                                var player = this.dalamud.ObjectTable.LocalPlayer;
                                if (player != null)
                                {
                                    ADS.CastLineAoe(ads, MathUtilities.GetAbsoluteAngleFromSourceToTarget(originalPosition, player.Position));
                                }
                            }, 9f).ChildOf(ads);
                            DelayedAction.Create(ads.CsWorld(), ads.Destruct, 15f).ChildOf(ads);
                        }
                    }
                }
                SameLineIfFits("ADS Stepped Leader");
                if (ImGui.Button("ADS Stepped Leader"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<ADS>(out var ads))
                        {
                            var originalPosition = player.Position;
                            ads.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                            DelayedAction.Create(ads.CsWorld(), () =>
                            {
                                var player = this.dalamud.ObjectTable.LocalPlayer;
                                if (player != null)
                                {
                                    ADS.CastSteppedLeader(ads, player.Position);
                                }
                            }, 3f).ChildOf(ads);
                            DelayedAction.Create(ads.CsWorld(), () =>
                            {
                                var player = this.dalamud.ObjectTable.LocalPlayer;
                                if (player != null)
                                {
                                    ADS.CastSteppedLeader(ads, player.Position);
                                }
                            }, 9f).ChildOf(ads);
                            DelayedAction.Create(ads.CsWorld(), ads.Destruct, 15f).ChildOf(ads);
                        }
                    }
                }

                if (ImGui.Button("Close Tether to Target"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        var target = player.TargetObject;
                        if (target != null)
                        {
                            if (this.entityManager.TryCreateEntity<DistanceSnapshotTether>(out var tether))
                            {
                                DistanceSnapshotTether.SetTetherVfx(tether, TetherOmen.TetherVfx.ActivatedClose, player, target)
                                    .Set(new DistanceSnapshotTether.VfxOnFail(["vfx/monster/m0005/eff/m0005sp_15t0t.avfx"]))
                                    .Set(new DistanceSnapshotTether.Tether((e) => { Stun.ApplyToTarget(e, 5); }))
                                    .Set(new DistanceSnapshotTether.FailWhenFurtherThan(10));

                                DelayedAction.Create(tether.CsWorld(), () =>
                                {
                                    tether.Add<DistanceSnapshotTether.Activated>();
                                }, 3f).ChildOf(tether);
                            }
                        }
                    }
                }

                SameLineIfFits("Far Tether to Target");

                if (ImGui.Button("Far Tether to Target"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        var target = player.TargetObject;
                        if (target != null)
                        {
                            if (this.entityManager.TryCreateEntity<DistanceSnapshotTether>(out var tether))
                            {
                                DistanceSnapshotTether.SetTetherVfx(tether, TetherOmen.TetherVfx.ActivatedFar, player, target)
                                    .Set(new DistanceSnapshotTether.VfxOnFail(["vfx/monster/m0005/eff/m0005sp_15t0t.avfx"]))
                                    .Set(new DistanceSnapshotTether.Tether((e) => { Stun.ApplyToTarget(e, 5); }))
                                    .Set(new DistanceSnapshotTether.FailWhenCloserThan(10));

                                DelayedAction.Create(tether.CsWorld(), () =>
                                {
                                    tether.Add<DistanceSnapshotTether.Activated>();
                                }, 3f).ChildOf(tether);
                            }
                        }
                    }
                }

                if (ImGui.Button("Expanding Puddle"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<ExpandingPuddle>(out var puddle))
                        {
                            puddle.Set(new ExpandingPuddle.Component(
                                "bgcommon/world/common/vfx_for_btl/b0801/eff/b0801_yuka_o.avfx",
                                0.5f,
                                10.0f,
                                1.0f,
                                10.0f));
                            puddle.Set(new Position(player.Position));
                            puddle.Set(new Rotation(player.Rotation));
                            puddle.Set(new Scale(Vector3.One));
                        }
                    }
                }
                SameLineIfFits("Star");
                if (ImGui.Button("Star"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Star>(out var star))
                        {
                            star.Set(new Star.Component(
                                Type: Star.Type.Long,
                                OmenTime: 3.0f,
                                VfxPath: "vfx/monster/gimmick5/eff/x6r7_b3_g08_c0p.avfx",
                                OnHit: e => { Stun.ApplyToTarget(e, 2.0f); }));
                            star.Set(new Position(player.Position));
                            star.Set(new Rotation(player.Rotation));
                        }
                    }
                }

                if (ImGui.Button("Tornado"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;

                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Tornado>(out var tornado))
                        {
                            tornado.Set(new Position(player.Position));
                            DelayedAction.Create(tornado.CsWorld(), () =>
                            {
                                tornado.Destruct();
                            }, 10f).ChildOf(tornado);
                        }
                    }
                }

                SameLineIfFits("Donut Tornado");

                if (ImGui.Button("Donut Tornado"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;

                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<OctetDonut>(out var tornado))
                        {
                            tornado.Set(new Position(player.Position));
                            DelayedAction.Create(tornado.CsWorld(), () =>
                            {
                                tornado.Destruct();
                            }, 26f).ChildOf(tornado);
                        }
                    }
                }

                if (ImGui.Button("Transition ADS"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;

                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<RepellingCannonADS>(out var ads))
                        {
                            ads.Set(new Position(player.Position));
                        }
                    }
                }

                SameLineIfFits("Transition Melusine");

                if (ImGui.Button("Transition Melusine"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;

                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<CircleBladeMelusine>(out var melusine))
                        {
                            melusine.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }

                SameLineIfFits("Transition Kaliya");

                if (ImGui.Button("Transition Kaliya"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;

                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<NerveGasKaliya>(out var kaliya))
                        {
                            kaliya.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }

                if (ImGui.Button("Add Temperature"))
                {
                    commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                    {
                        Temperature.SetTemperature(e);
                    });
                }
                SameLineIfFits("Incr Heat");
                if (ImGui.Button("Incr Heat"))
                {
                    commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                    {
                        Temperature.HeatChangedEvent(e, 50);
                    });
                }
                SameLineIfFits("Decr Heat");
                if (ImGui.Button("Decr Heat"))
                {
                    commonQueries.LocalPlayerQuery.Each((Entity e, ref Player.Component pc) =>
                    {
                        Temperature.HeatChangedEvent(e, -50);
                    });
                }
                SameLineIfFits("Spawn Liquid Heaven");
                if (ImGui.Button("Spawn Liquid Heaven"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<LiquidHeaven>(out var LiquidHeaven))
                        {
                            LiquidHeaven.Set(new Position(player.Position))
                                        .Set(new Rotation(player.Rotation));
                        }
                    }
                }

                if (ImGui.Button("Fire Tornado"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<FireTornadoEntity>(out var fireDonut))
                        {
                            fireDonut.Set(new Position(player.Position))
                                     .Set(new Rotation(player.Rotation));

                            DelayedAction.Create(fireDonut.CsWorld(), () =>
                            {
                                FireTornadoEntity.DonutMech(fireDonut);
                                DelayedAction.Create(fireDonut.CsWorld(), () =>
                                {
                                    FireTornadoEntity.NetworkedAttack1(fireDonut, Guid.NewGuid().ToString());
                                }, FireTornadoEntity.Donut.OmenDuration).ChildOf(fireDonut);
                            }, 3f).ChildOf(fireDonut);
                            DelayedAction.Create(fireDonut.CsWorld(), () =>
                            {
                                fireDonut.Destruct();
                            }, 7f);
                        }
                    }
                }
                SameLineIfFits("ArticulatedBit");
                if (ImGui.Button("ArticulatedBit"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<ArticulatedBit>(out var bit))
                        {
                            bit
                                .Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation))
                                .Set(new ArticulatedBit.Component(ArticulatedBit.ModelType.LeftHand, [player]));
                        }
                    }
                }

                if (ImGui.Button("Shanoa"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        using var q = World.Query<Shanoa.Component>();
                        var shanoa = q.First();
                        if (shanoa.IsValid())
                        {
                            shanoa.Set(new Shanoa.TargetPosition(player.Position));
                            if (shanoa.TryGet(out Position position))
                            {
                                var toPlayer = player.Position - position.Value;
                                shanoa.Set(new Shanoa.TargetRotation(
                                    MathUtilities.VectorToRotation(toPlayer.ToVector2())));
                            }
                            shanoa.Set(new ChatBubble("Meow! Purrrrrr...♪"));
                        }
                        else if (entityManager.TryCreateEntity<Shanoa>(out shanoa))
                        {
                            shanoa
                                .Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation))
                                .Set(new Shanoa.Component(6.0f, 7.0f))
                                .Set(new ChatBubble("Meow!♪"));
                        }

                    }
                }
                SameLineIfFits(":");
                ImGui.Text(":");
                SameLineIfFits("itch");
                if (ImGui.Button("itch"))
                {
                    using var q = World.Query<Shanoa.Component>();
                    q.Each((Entity e, ref Shanoa.Component _) =>
                    {
                        e.Stage().Set(new OneTimeModelTimeline(Shanoa.ScratchSelfAnimationId));
                    });
                }
                SameLineIfFits("stretch");
                if (ImGui.Button("stretch"))
                {
                    using var q = World.Query<Shanoa.Component>();
                    q.Each((Entity e, ref Shanoa.Component _) =>
                    {
                        e.Stage().Set(new OneTimeModelTimeline(Shanoa.StretchAnimationId));
                    });
                }
                SameLineIfFits("attack");
                if (ImGui.Button("attack"))
                {
                    using var q = World.Query<Shanoa.Component>();
                    q.Each((Entity e, ref Shanoa.Component _) =>
                    {
                        e.Stage().Set(new OneTimeModelTimeline(Shanoa.AttackAnimationId));
                    });
                }
                SameLineIfFits("Looper");
                if (ImGui.Button("Looper"))
                {
                    using var q = World.Query<Shanoa.Component>();
                    q.Each((Entity e, ref Shanoa.Component _) =>
                    {
                        World.Entity()
                            .Set(new Model(392))
                            .Set(new LocalPosition(new(0, -0.1f, 0)))
                            .Set(new Rotation())
                            .Set(new ActorVfx("vfx/common/eff/abnormal_st_circle_c0i.avfx"))
                            .Set(new UniformScale(0.4f))
                            .Set(new ModelHeight(-1.66667f))
                            .ChildOf(e);
                    });
                }
                SameLineIfFits("Goku");
                if (ImGui.Button("Goku"))
                {
                    using var q = World.Query<Shanoa.Component, Model>();
                    q.Each((Entity e, ref Shanoa.Component _, ref Model model) =>
                    {
                        var go = dalamud.ObjectTable.GetGameObjectByIndex(model.ObjectIndex);
                        if (go != null)
                        {
                            vfxSpawn.SpawnActorVfx("vfx/common/eff/itm_sp03_c0c.avfx", go, go);
                            vfxSpawn.SpawnActorVfx("vfx/common/eff/itm_sp03_c1c.avfx", go, go);
                        }
                    });
                }

                if (ImGui.Button("Screw"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        ICharacter target = player;
                        if (player.TargetObject != null && player.TargetObject is ICharacter)
                        {
                            target = (ICharacter)player.TargetObject;
                        }
                        if (this.entityManager.TryCreateEntity<Screw>(out Entity screw))
                        {
                            var rotationDirection = random.Next(2) == 0 ? Screw.Direction.Clockwise : Screw.Direction.Counterclockwise;
                            screw.Set(new Screw.Component(true, rotationDirection, target));
                            screw.Add<Screw.ClientControlled>();
                        }
                    }
                }

                if (ImGui.Button("SirenDynamo"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<SirenDynamo>(out var dynamo))
                        {
                            dynamo
                                .Set(new SirenDynamo.Component((e) =>
                                    {
                                        if (player.IsDead) { return; }
                                        if (player.HasTranscendance())
                                        {
                                            vfxSpawn.PlayInvulnerabilityEffect(player);
                                        }
                                        else
                                        {
                                            DamageDown.ApplyToTarget(e, 5.0f);
                                        }
                                    }))
                                .Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }
                SameLineIfFits("TrineSurround");
                if (ImGui.Button("TrineSurround"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<TrineSurround>(out var trineSurround))
                        {
                            trineSurround
                                //.Set(new TrineSurround.Component(3, 3, (1, 1)))
                                .Set(new TrineSurround.Component(1, 1, (0, 0)))
                                .Set(new Position(player.Position));
                        }
                    }
                }
            }
        }

        if (ImGui.CollapsingHeader("Test Attacks (Networked)"))
        {
            this.networkClientUi.DrawConfig();
            using (ImRaii.Disabled(!this.networkClient.IsConnected))
            {
                if (ImGui.Button("Clear Networked Mechanics"))
                {
                    this.networkClient.SendAsync(new Message
                    {
                        action = Message.Action.ClearMechanics,
                    }).SafeFireAndForget();
                }

                SameLineIfFits("Clear Networked Conditions");
                if (ImGui.Button("Clear Networked Conditions"))
                {
                    this.networkClient.SendAsync(new Message
                    {
                        action = Message.Action.ClearConditions,
                    }).SafeFireAndForget();
                }

                if (ImGui.Button("Spread"))
                {
                    this.networkClient.SendAsync(new Message
                    {
                        action = Message.Action.StartMechanic,
                        startMechanic = new Message.StartMechanicPayload
                        {
                            requestId = Guid.NewGuid().ToString(),
                            mechanicId = (uint)NetworkMechanic.Spread,
                        }
                    }).SafeFireAndForget();
                }
                SameLineIfFits("Enum");
                if (ImGui.Button("Enum"))
                {
                    this.networkClient.SendAsync(new Message
                    {
                        action = Message.Action.StartMechanic,
                        startMechanic = new Message.StartMechanicPayload
                        {
                            requestId = Guid.NewGuid().ToString(),
                            mechanicId = (uint)NetworkMechanic.Enumeration,
                        }
                    }).SafeFireAndForget();
                }
                SameLineIfFits("Place Trap");
                if (ImGui.Button("Place Trap"))
                {
                    var placeEntity = World.Entity()
                        .Set(new PlaceMechanicWithMouse(3));
                    World.Entity()
                        .Set(new Message.StartMechanicPayload
                        {
                            requestId = Guid.NewGuid().ToString(),
                            mechanicId = (uint)NetworkMechanic.ExplosiveTrap,
                        })
                        .ChildOf(placeEntity);
                }

                if (debug)
                {
                    ImGui.Text("TEA");
                    if (ImGui.Button("LC Tower"))
                    {
                        var player = this.dalamud.ObjectTable.LocalPlayer;
                        if (player != null)
                        {
                            this.networkClient.SendAsync(new Message
                            {
                                action = Message.Action.StartMechanic,
                                startMechanic = new Message.StartMechanicPayload
                                {
                                    requestId = Guid.NewGuid().ToString(),
                                    mechanicId = (uint)NetworkMechanic.TeaHawkBlasterTower,
                                    worldPositionX = player.Position.X,
                                    worldPositionY = player.Position.Y,
                                    worldPositionZ = player.Position.Z,
                                    rotation = player.Rotation,
                                }
                            }).SafeFireAndForget();
                        }
                    }

                    if (ImGui.Button("Shanoa##Networked"))
                    {
                        var player = this.dalamud.ObjectTable.LocalPlayer;
                        if (player != null)
                        {
                            this.networkClient.SendAsync(new Message
                            {
                                action = Message.Action.StartMechanic,
                                startMechanic = new Message.StartMechanicPayload
                                {
                                    requestId = NetworkMechanic.TeaSpawnShanoa.ToString(),
                                    mechanicId = (uint)NetworkMechanic.TeaSpawnShanoa,
                                    worldPositionX = player.Position.X,
                                    worldPositionY = player.Position.Y,
                                    worldPositionZ = player.Position.Z,
                                    rotation = player.Rotation,
                                }
                            }).SafeFireAndForget();
                        }
                    }
                    ImGui.SameLine();
                    ImGui.Text(":");
                    ImGui.SameLine();
                    if (ImGui.Button("BJCC##Shanoa"))
                    {
                        var player = this.dalamud.ObjectTable.LocalPlayer;
                        if (player != null)
                        {
                            this.networkClient.SendAsync(new Message
                            {
                                action = Message.Action.StartMechanic,
                                startMechanic = new Message.StartMechanicPayload
                                {
                                    requestId = Guid.NewGuid().ToString(),
                                    mechanicId = (uint)NetworkMechanic.TeaShowShanoa,
                                    worldPositionX = player.Position.X,
                                    worldPositionY = player.Position.Y,
                                    worldPositionZ = player.Position.Z,
                                    rotation = player.Rotation,
                                    extraData = "1",
                                }
                            }).SafeFireAndForget();
                        }
                    }
                    ImGui.SameLine();
                    ImGui.Text("|");
                    ImGui.SameLine();
                    if (ImGui.Button("Show Guidance Markers"))
                    {
                        this.networkClient.SendAsync(new Message
                        {
                            action = Message.Action.StartMechanic,
                            startMechanic = new Message.StartMechanicPayload
                            {
                                requestId = Guid.NewGuid().ToString(),
                                mechanicId = (uint)NetworkMechanic.TeaShowShanoaGuidanceMarkers,
                            }
                        }).SafeFireAndForget();
                    }

                    ImGui.Text("Give self Nisi:");
                    ImGui.SameLine();
                    if (ImGui.Button("None##Nisi"))
                    {
                        this.networkClient.SendAsync(new Message
                        {
                            action = Message.Action.StartMechanic,
                            startMechanic = new Message.StartMechanicPayload
                            {
                                requestId = Guid.NewGuid().ToString(),
                                mechanicId = (uint)NetworkMechanic.TeaUpdateNisiStatus,
                                extraData = "0",
                            }
                        }).SafeFireAndForget();
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Alpha##Nisi"))
                    {
                        this.networkClient.SendAsync(new Message
                        {
                            action = Message.Action.StartMechanic,
                            startMechanic = new Message.StartMechanicPayload
                            {
                                requestId = Guid.NewGuid().ToString(),
                                mechanicId = (uint)NetworkMechanic.TeaUpdateNisiStatus,
                                extraData = "1",
                            }
                        }).SafeFireAndForget();
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Beta##Nisi"))
                    {
                        this.networkClient.SendAsync(new Message
                        {
                            action = Message.Action.StartMechanic,
                            startMechanic = new Message.StartMechanicPayload
                            {
                                requestId = Guid.NewGuid().ToString(),
                                mechanicId = (uint)NetworkMechanic.TeaUpdateNisiStatus,
                                extraData = "2",
                            }
                        }).SafeFireAndForget();
                    }

                    if (ImGui.Button("Nisi Tower"))
                    {
                        var player = this.dalamud.ObjectTable.LocalPlayer;
                        if (player != null)
                        {
                            this.networkClient.SendAsync(new Message
                            {
                                action = Message.Action.StartMechanic,
                                startMechanic = new Message.StartMechanicPayload
                                {
                                    requestId = Guid.NewGuid().ToString(),
                                    mechanicId = (uint)NetworkMechanic.TeaNisiTower,
                                    worldPositionX = player.Position.X,
                                    worldPositionY = player.Position.Y,
                                    worldPositionZ = player.Position.Z,
                                    rotation = player.Rotation,
                                    extraData = "1",
                                }
                            }).SafeFireAndForget();
                        }
                    }

                    if (ImGui.Button("Super Jump Enum"))
                    {
                        this.networkClient.SendAsync(new Message
                        {
                            action = Message.Action.StartMechanic,
                            startMechanic = new Message.StartMechanicPayload
                            {
                                requestId = Guid.NewGuid().ToString(),
                                mechanicId = (uint)NetworkMechanic.TeaSuperJumpEnumeration,
                                extraData = this.dalamud.PlayerState.ContentId.ToString(),
                            }
                        }).SafeFireAndForget();
                    }
                    SameLineIfFits("Apoc Spread");
                    if (ImGui.Button("Apoc Spread"))
                    {
                        var player = this.dalamud.ObjectTable.LocalPlayer;
                        if (player != null)
                        {
                            this.networkClient.SendAsync(new Message
                            {
                                action = Message.Action.StartMechanic,
                                startMechanic = new Message.StartMechanicPayload
                                {
                                    requestId = Guid.NewGuid().ToString(),
                                    mechanicId = (uint)NetworkMechanic.TeaApocalypticRaySpreads,
                                    worldPositionX = player.Position.X,
                                    worldPositionY = player.Position.Y,
                                    worldPositionZ = player.Position.Z,
                                    rotation = player.Rotation,
                                }
                            }).SafeFireAndForget();
                        }
                    }

                    if (ImGui.Button("Screw##Networked"))
                    {
                        var player = this.dalamud.ObjectTable.LocalPlayer;
                        if (player != null)
                        {
                            ICharacter target = player;
                            if (player.TargetObject != null && player.TargetObject is ICharacter)
                            {
                                target = (ICharacter)player.TargetObject;
                            }
                            var direction = random.Next(2);
                            networkClient.SendAsync(new Message
                            {
                                action = Message.Action.StartMechanic,
                                startMechanic = new Message.StartMechanicPayload
                                {
                                    mechanicId = (uint)NetworkMechanic.TeaScrewdriverTarget,
                                    requestId = nameof(NetworkMechanic.TeaScrewdriverTarget) + $"_{Guid.NewGuid()}",
                                    extraData = string.Join(",", [target.GetContentId(), direction]),
                                }
                            }).SafeFireAndForget();
                        }
                    }
                }
            }
        }

        if (debug)
        {
            if (ImGui.CollapsingHeader("Models"))
            {
                if (ImGui.Button("Chefbingus"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Chefbingus>(out var carby))
                        {
                            carby.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }
                SameLineIfFits("Shanoa");
                if (ImGui.Button("Shanoa"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Shanoa>(out var shanoa))
                        {
                            shanoa.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }
                SameLineIfFits("Chakram");
                if (ImGui.Button("Chakram"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<SteamChakram>(out var chakram))
                        {
                            chakram.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }
                SameLineIfFits("Gear");
                if (ImGui.Button("Gear"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Gear>(out var gear))
                        {
                            gear.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }
                SameLineIfFits("Bolt");
                if (ImGui.Button("Bolt"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        if (this.entityManager.TryCreateEntity<Bolt>(out var bolt))
                        {
                            bolt.Set(new Position(player.Position))
                                .Set(new Rotation(player.Rotation));
                        }
                    }
                }
                SameLineIfFits("Bananas");
                if (ImGui.Button("Bananas"))
                {
                    var player = this.dalamud.ObjectTable.LocalPlayer;
                    if (player != null)
                    {
                        var rotation = Quaternion.CreateFromYawPitchRoll(player.Rotation, 0.45f * MathF.PI, 0);
                        Stage.Entity()
                            .Set(new Prop(new()
                            {
                                WeaponModelId =
                                {
                                    Id = 9001,
                                    Type = 97,
                                    Variant = 1,
                                },
                            }))
                            .Set(new Position(player.Position + 0.7f * Vector3.UnitY))
                            .Set(new FullRotation(rotation))
                            .Set(new Scale(Vector3.One));
                    }
                }

                ImGui.SetNextItemWidth(120);
                ImGui.InputInt("ModelCharaId", ref debugModelCharaId);
                ImGui.SameLine();
                if (ImGui.ArrowButton("##mcharaDec", ImGuiDir.Left)) { debugModelCharaId--; DebugSpawnModel(); }
                ImGui.SameLine();
                if (ImGui.ArrowButton("##mcharaInc", ImGuiDir.Right)) { debugModelCharaId++; DebugSpawnModel(); }
                ImGui.SameLine();
                if (!debugSpawnedModel.IsValid() && ImGui.Button("Spawn Model")) DebugSpawnModel();
                if (debugSpawnedModel.IsValid() && ImGui.Button("Despawn"))
                {
                    debugSpawnedModel.Destruct();
                    debugSpawnedModel = default;
                }
            }

            if (ImGui.CollapsingHeader("VFX"))
            {
                ImGui.InputText("VFX Path", ref debugVfxPath);
                using (var iconFont = ImRaii.PushFont(UiBuilder.IconFont))
                {
                    ImGui.SameLine();
                    if (ImGui.Button($"{FontAwesomeIcon.Paste.ToIconString()}##DebugVfxPaste"))
                    {
                        debugVfxPath = ImGui.GetClipboardText();
                    }
                    ImGui.SameLine();
                    ImGui.Text(FontAwesomeIcon.ExclamationTriangle.ToIconString());
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35.0f);
                    ImGui.TextUnformatted("Spawning an invalid VFX path will crash the game!");
                    ImGui.PopTextWrapPos();
                    ImGui.EndTooltip();
                }

                var scale = debugVfxScale;
                if (ImGui.InputFloat3("Scale", ref scale))
                {
                    if (debugVfxScaleEqualized)
                    {
                        if (scale.X != debugVfxScale.X)
                        {
                            debugVfxScale = scale.X * Vector3.One;
                        }
                        else if (scale.Y != debugVfxScale.Y)
                        {
                            debugVfxScale = scale.Y * Vector3.One;
                        }
                        else if (scale.Z != debugVfxScale.Z)
                        {
                            debugVfxScale = scale.Z * Vector3.One;
                        }
                    }
                    else
                    {
                        debugVfxScale = scale;
                    }
                }
                ImGui.SameLine();
                ImGui.Checkbox("##DebugVfxScaleEqualized", ref debugVfxScaleEqualized);
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35.0f);
                    ImGui.TextUnformatted("Keep all scale component values equal");
                    ImGui.PopTextWrapPos();
                    ImGui.EndTooltip();
                }

                ImGui.Checkbox("Use Alternate Model", ref debugVfxUseAlternateModel);

                if (!debugSpawnedVfx.IsValid())
                {
                    var validVfxPath = GameUtilities.IsValidVfxPath(debugVfxPath);
                    using (ImRaii.Disabled(!validVfxPath))
                    {
                        if (ImGui.Button("Spawn VFX"))
                        {
                            var localPlayer = dalamud.ObjectTable.LocalPlayer;
                            if (localPlayer != null && !string.IsNullOrEmpty(debugVfxPath))
                            {
                                var target = localPlayer.TargetObject;
                                debugSpawnedVfx = World.Entity();

                                World.Entity()
                                    .Set(new StaticVfx(debugVfxPath))
                                    .Set(new Position(localPlayer.Position))
                                    .Set(new Rotation(localPlayer.Rotation))
                                    .Set(new Scale(debugVfxScale))
                                    .ChildOf(debugSpawnedVfx);

                                Entity actor;
                                if (!debugVfxUseAlternateModel)
                                {
                                    actor = World.Entity()
                                        .Set(new ActorVfx(debugVfxPath))
                                        .Set(new ActorVfxSource(localPlayer))
                                        .Set(new Scale(debugVfxScale))
                                        .ChildOf(debugSpawnedVfx);
                                }
                                else
                                {
                                    actor = World.Entity()
                                        .Set(new Model(392))
                                        .Set(new LocalPosition(localPlayer.Position))
                                        .Set(new Rotation(localPlayer.Rotation))
                                        .Set(new ActorVfx(debugVfxPath))
                                        .Set(new UniformScale(debugVfxScale.X))
                                        .Set(new ModelHeight(debugVfxScale.X))
                                        .ChildOf(debugSpawnedVfx);
                                }

                                if (localPlayer.TargetObject != null)
                                {
                                    actor.Set(new ActorVfxTarget(localPlayer.TargetObject));
                                }

                                debugSpawnedVfx.Set(new LinkedEntity(actor));
                            }
                        }
                    }
                    if (!validVfxPath)
                    {
                        ImGui.SameLine();
                        ImGui.TextColored(new Vector4(1, 0, 0, 1), "Invalid VFX path");
                    }
                }

                if (debugSpawnedVfx.IsValid() && ImGui.Button("Despawn"))
                {
                    debugSpawnedVfx.Destruct();
                }
            }

            if (ImGui.CollapsingHeader("Sound"))
            {
                ImGui.InputText("SFX Path", ref debugSfxPath);
                using (var iconFont = ImRaii.PushFont(UiBuilder.IconFont))
                {
                    ImGui.SameLine();
                    if (ImGui.Button($"{FontAwesomeIcon.Paste.ToIconString()}##DebugSfxPaste"))
                    {
                        debugSfxPath = ImGui.GetClipboardText();
                    }
                }
                var validSfxPath = GameUtilities.IsValidSfxPath(debugSfxPath);
                using (ImRaii.Disabled(!validSfxPath))
                {
                    if (ImGui.Button("Play SFX"))
                    {
                        resourceLoader.PlaySound(debugSfxPath, 0);
                    }
                }
                if (!validSfxPath)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(new Vector4(1, 0, 0, 1), "Invalid SFX path");
                }
            }

            if (ImGui.CollapsingHeader("Encounter Override"))
            {
                if (ImGui.Button("Clear Override"))
                {
                    encounterManager.ForceActivateEncounter(null);
                }

                foreach (var enc in encounterManager.Encounters)
                {
                    SameLineIfFits(enc.Name);
                    if (ImGui.Button(enc.Name))
                    {
                        encounterManager.ForceActivateEncounter(enc);
                    }
                }

                ImGui.TextColored(new Vector4(1, 1, 0, 1), "Active: " + (encounterManager.ActiveEncounter?.Name ?? "None"));
            }

            if (ImGui.CollapsingHeader("Mechanic Triggers"))
            {
                if (encounterManager.ActiveEncounter == null)
                {
                    ImGui.Text("No active encounter");
                }
                else
                {
                    ImGui.Text("Global Events:");
                    if (ImGui.Button("Combat Start"))
                    {
                        foreach (var mechanic in encounterManager.ActiveEncounter.GetMechanics())
                        {
                            mechanic.OnCombatStart();
                        }
                    }
                    SameLineIfFits("Combat End");
                    if (ImGui.Button("Combat End"))
                    {
                        foreach (var mechanic in encounterManager.ActiveEncounter.GetMechanics())
                        {
                            mechanic.OnCombatEnd();
                        }
                    }
                    SameLineIfFits("Director: Commence");
                    if (ImGui.Button("Director: Commence"))
                    {
                        encounterManager.ActiveEncounter.IncrementRngSeed();
                        foreach (var mechanic in encounterManager.ActiveEncounter.GetMechanics())
                        {
                            mechanic.OnDirectorUpdate(DirectorUpdateCategory.Commence);
                        }
                    }
                    SameLineIfFits("Director: Wipe");
                    if (ImGui.Button("Director: Wipe"))
                    {
                        foreach (var mechanic in encounterManager.ActiveEncounter.GetMechanics())
                        {
                            mechanic.OnDirectorUpdate(DirectorUpdateCategory.Wipe);
                        }
                    }

                    ImGui.Separator();
                    ImGui.Text("Individual Mechanics:");
                    foreach (var mechanic in encounterManager.ActiveEncounter.GetMechanics())
                    {
                        var name = mechanic.GetType().Name;
                        if (ImGui.TreeNode(name))
                        {
                            if (ImGui.Button($"Simulate##{name}"))
                            {
                                mechanic.DebugSimulate();
                            }
                            SameLineIfFits($"OnCombatStart##{name}");
                            if (ImGui.Button($"OnCombatStart##{name}"))
                            {
                                mechanic.OnCombatStart();
                            }
                            SameLineIfFits($"OnCombatEnd##{name}");
                            if (ImGui.Button($"OnCombatEnd##{name}"))
                            {
                                mechanic.OnCombatEnd();
                            }
                            SameLineIfFits($"Reset##{name}");
                            if (ImGui.Button($"Reset##{name}"))
                            {
                                mechanic.Reset();
                            }
                            ImGui.TreePop();
                        }
                    }
                }
            }
        }
    }
}
