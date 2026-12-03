using MioGame;
using MioModdingApi;
using MioModLoader;
using System.Runtime.InteropServices;
using static MioGame.GlobalFunctions.engine.gui;
using static MioGame.GlobalFunctions.Functions;
using System.Text;
using MioGame.GlobalFunctions.game;

namespace MioBossRefightMod;

public unsafe class MioBossRefightMod : Mod
{

    // ---- ImGui enum values ----
    private const int Cond_FirstUseEver = 1 << 2;    // 4
    private const int Cond_Always = 1 << 0;    // 1
    private const int WindowFlags_NoDocking = 1 << 21;

    private const int ImGuiSliderFlags_NoInput = 1 << 7;
    private const int ImGuiSliderFlags_ClampOnInput = 1 << 9;
    private const int ImGuiSliderFlags_ClampZeroRange = 1 << 10;

    private readonly Dictionary<string, BossInfo> Boss_Locations = new()
    {
        { "Ati", new BossInfo(-1441f, 1703f, "BOSS:SASUKE") }, // TODO: Need to figure out how to yoink Mio out of the cutscene afterwards
        { "Egis", new BossInfo(-1680f, 1539f, "BOSS:CRABASH") },
        { "Acat", new BossInfo(-2046f, 1868f, "BOSS:BLACKSMITH") },
        { "Atmos", new BossInfo(-2650f, 1413f, "BOSS:TRAPU") },
        { "Poltergates", new BossInfo(-2582f, 1576f, "BOSS:DOOR") },
        { "Calderon", new BossInfo(-3199f, 1752f, "BOSS:ZANGY") },
        { "Ancille & Targa", new BossInfo(-3643f, 1847f, "BOSS:TWIN_CRABASH") },
        { "Sol & Vin", new BossInfo(-2541f, 2309f, "BOSS:TWIN") },
        { "Flora", new BossInfo(-815f, 1426f, "BOSS:VINE") },
        { "Crow", new BossInfo(-1229f, 1638f, "BOSS:SCARECROW") },
        { "Shii", new BossInfo(-123f, 2420f, "BOSS:SHII") }, // TODO: Need to figure out how to yoink Mio out of the cutscene afterwards
        { "Friends :)", new BossInfo(48, 1915f, "BOSS:SPIDY") },
        { "Nabuu", new BossInfo(-272f, 1901f, "BOSS:BAMBY") },
        { "Lombre", new BossInfo(-251f, 1634f, "BOSS:DEVOURER") },
        { "AnRa", new BossInfo(-3215f, 482f, "BOSS:PROJEKT") },
        { "Debby", new BossInfo(-1647f, 440f, "BOSS:RAMBO") }, // TODO: this will need extra stuff to make work
        { "Sawlong", new BossInfo(-1397f, 593f, "BOSS:SAW_LONGUE") },
        { "Vlad", new BossInfo(-916f, 464f, "BOSS:WASHING_MACHINE") },
    };

    private readonly string[] Default_boss_rush_order = [
        "Egis",
        "Acat",
        "Flora",
        "Crow",
        "Calderon",
        "Checkpoint",
        "Lombre",
        "Atmos",
        "Poltergates",
        "Nabuu",
        "Checkpoint",
        // "Sawlong",
        // "Debby",
        "Friends :)",
        "Ancille & Targa",
        "AnRa",
        "Vlad",
        "Sol & Vin",
        // "Ati",
        // "Shii",
    ];

    private string[] Current_boss_rush_order = [];

    // ---- gui state ----
    private bool _isOpen;          // menu starts closed; INSERT opens it
    private bool _keybindWasDown;
    private bool _pollPrimed;
    private string Boss_refight_request = "";
    private int Boss_refight_step = -1;
    private bool Nexus_teleport = false;
    private Vec_float_3 boss_camera_pos = new();

    // boss rush state

    private bool Started_boss_rush = false;
    private int Current_boss_index = -1;

    // boss health state
    private string boss_name = "";
    private float boss_cur_health = 0f;
    private float boss_max_health = 0f;
    private float boss_init_max_health = 0f;
    private float boss_decay_health = 0f;
    private float last_hit_amount = 0f;
    private bool mio_in_boss_fight = false;

    private bool died_recently = false;
    private int died_recently_counter = -1;

    // Mod options
    private static ModMenuPage? modPage;

    private ToggleOption? close_menu_option;
    private ToggleOption? health_info_option;
    private ToggleOption? heal_start_option;
    private KeybindOption? menu_keybind;
    private NumberOption? wait_time_option;

    // Upgrade counts
    private int attackUpgrades = 0;
    private bool updateAttackUpgrades = false;
    private int extraCoatings = 0;
    private bool updateExtraCoatings = false;
    private int trinketSlots = 0;
    private bool updateTrinketSlots = false;

    private string updateUnlock = "";
    private bool hasSlash = false;
    private bool hasHairpin = false;
    private bool hasHarvester = false;
    private bool hasDodge = false;
    private bool hasGlide = false;
    private bool hasStriders = false;
    private bool hasSlingshot = false;
    private bool hasFlowingSteps = false;

    private Halyn_second_encounter* halynEncounter;

    public override void Initialize()
    {
        Hooks();

        ConnectMenus();
    }

    public void Hooks()
    {
        On.MioGame.GlobalFunctions.engine.On_gui.gui_render.Prefix += Gui_render_Prefix;
        On.MioGame.GlobalFunctions.game.On_boss.default_boss_health_bar.Prefix += Boss_health_bar_prefix;
        On.MioGame.On_Game.fixed_update.Prefix += Fixed_update_Prefix;
        On.MioGame.On_Game.update_camera.Prefix += Update_cam_prefix;
        On.MioGame.On_Game.load_save.Suffix += Load_save_suffix;
        On.MioGame.On_Halyn_second_encounter.activate.Suffix += Halyn_second_activate_suffix;
        On.MioGame.On_Halyn_second_encounter.deactivate.Suffix += Halyn_second_deactivate_prefix;
        LogMessage("Connected hooks");
    }

    public void ConnectMenus()
    {
        modPage = ModMenu.RegisterMod(this, "Boss Refight Mod", "Boss Refight Mod Options");

        close_menu_option = modPage.RegisterToggle("close_menu", "Close Menu", true, "Close the menu after starting a boss");
        health_info_option = modPage.RegisterToggle("health_info", "Show boss health info", false, "Show detailed information about a boss' health in the menu");
        heal_start_option = modPage.RegisterToggle("heal_start", "Heal before fights", false, "Heals you before starting a boss (not yet implemented)");
        menu_keybind = modPage.RegisterKeybind("menu_keybind", "Boss fight menu", defaultKey: MioGame.Key.Key_insert, description: "Button to open the menu", controller: false);
        wait_time_option = modPage.RegisterNumber("wait_time", "Wait time between bosses", 0, 10, 1, 2, "How long to wait after beating a boss to move on to the next boss during boss rush");
        LogMessage("Registered options");
    }

    private void Load_save_suffix(MioGame.Game* game)
    {
        attackUpgrades = GetFlagTypeCount(game, "ATTACK_POWER", 5);
        extraCoatings = GetFlagCount(game, "RESOURCE:EXTRA_SHIELDS");
        trinketSlots = GetFlagTypeCount(game, "TRINKET_SLOT_UPGRADE", 7);

        hasSlash = HasFlag(game, "UNLOCK:SLASH");
        hasHairpin = HasFlag(game, "UNLOCK:HOOK");
        hasHarvester = HasFlag(game, "UNLOCK:HIT_RECHARGE");
        hasDodge = HasFlag(game, "UNLOCK:BLOCK");
        hasGlide = HasFlag(game, "UNLOCK:GLIDE");
        hasStriders = HasFlag(game, "UNLOCK:SPIDER");
        hasSlingshot = HasFlag(game, "UNLOCK:ORB_SHOOT");
        hasFlowingSteps = HasFlag(game, "UNLOCK:SPIDER_GOO");
    }

    private void Update_cam_prefix(Game* game)
    {
        if (Boss_refight_step != -1 && Boss_refight_request != "")
        {
            game->game_cam.position = boss_camera_pos;
        }
    }

    private void Halyn_second_activate_suffix(Halyn_second_encounter* _this, Node2* n)
    {
        halynEncounter = _this;
        try
        {

            MioGame.String halyn = Util.StringToMioString("VOICE:HALYN");
            bool hasVoice = Globals.game.mio.has(&halyn);
            if (hasVoice && Boss_refight_request == "AnRa")
            {
                MioGame.GlobalFunctions.game.common.enable_node(_this->cutscene_root);
                MioGame.GlobalFunctions.game.common.enable_node(_this->hands_root);
                MioGame.GlobalFunctions.game.common.enable_node(_this->halyn_rig);

                _this->rt.state._value = Halyn_second_encounter.State.Arrival;
                _this->rt.state.Base.set_changed();
            }
        }
        catch (Exception err)
        {
            LogMessage($"Error in Halyn_second_activate_suffix: {err.Message}");
        }
    }

    private void Halyn_second_deactivate_prefix(Halyn_second_encounter* _this, Node2* n)
    {
        halynEncounter = null;
    }

    private void Gui_render_Prefix()
    {
        try
        {
            UpdateCursor();

            if (!_isOpen) return;

            // The devs added a custom kill switch to their ImGui fork. While
            // gui_disabled is set, Begin() marks every window Hidden and
            // returns false. Clear it for our windows, then restore it so the
            // game's own F11 logic stays in sync.
            bool wasDisabled = ImGui__is_gui_disabled();
            if (wasDisabled) ImGui__enable_gui();

            try
            {
                if (_isOpen) DrawMenu();
            }
            finally
            {
                if (wasDisabled) ImGui__disable_gui();
            }
        }
        catch (Exception ex)
        {
            // Runs on the game's render thread; never let this escape.
            LogMessage("[gui] draw error: " + ex);
        }
    }

    private void Boss_health_bar_prefix(TNode_Boss_fight_node bf, Boss_analyzer_state* s)
    {
        //Hooking into the boss health bar function is the easiest way to find the active boss' health
        Val_ref boss_data = bf.d->boss_node->data;
        MioGame.Boss* boss_info = (Boss*)boss_data.mem;

        // Mostly just want to display the name as a way to check that we have successfully found the current boss' health
        boss_name = Util.MioStringToString(*boss_data.struct_name());

        // If the health changes, report that as the damage of the latest hit
        float delta = Math.Abs(boss_cur_health - boss_info->health.rt.cur_health);
        if (delta > 0.1)
        {
            last_hit_amount = delta;
        }

        boss_max_health = boss_info->health.max_health;
        boss_init_max_health = boss_info->health.initial_max_health;
        boss_cur_health = boss_info->health.rt.cur_health;
        boss_decay_health = boss_info->health.decayed_health;
    }

    private bool Start_next_boss_rush_boss()
    {
        Current_boss_index++;
        if (Current_boss_index < Current_boss_rush_order.Length)
        {
            RequestBoss(Current_boss_rush_order[Current_boss_index]);
            return true;
        }
        return false;
    }

    private void Fixed_update_Prefix(MioGame.Game* __this)
    {
        PollToggle();
        Handle_boss_refight(__this);

        try
        {
            if (halynEncounter is not null)
            {
                if (__this->mio.loco.narrative.force_walk._value && halynEncounter->rt.state._value == Halyn_second_encounter.State.Outro)
                {
                    __this->mio.loco.narrative.force_walk._value = false;
                    __this->mio.loco.narrative.force_walk.Base.set_changed();
                }

                if (halynEncounter->rt.state._value == Halyn_second_encounter.State.Communion)
                {
                    halynEncounter->skip_cutscene();
                }
            }
        }
        catch (Exception err)
        {
            LogMessage($"Error while messing with halyn cutscene: {err.Message}");
        }

        if (Nexus_teleport)
        {
            Vec_float_3 new_cam_pos = New_camera_pos(__this->game_cam.position, __this->mio.loco.initial_position, -1388.715332f, 1551.128906f);
            __this->mio.move_to(new Vec_float_3() { Base = new _vec_storage_float_3() { x = -1388.715332f, y = 1551.128906f, z = 0.0f } });
            __this->game_cam.position = new_cam_pos;

            Nexus_teleport = false;
        }

        if (Started_boss_rush && Current_boss_index == -1)
        {
            Start_next_boss_rush_boss();
        }

        if (Started_boss_rush && __this->mio.life.dead._value)
        {
            Started_boss_rush = false;
            Current_boss_index = -1;
        }

        if (Started_boss_rush && !__this->mio_in_boss_fight && mio_in_boss_fight)
        {
            died_recently = true;
            died_recently_counter = 0;
        }
        mio_in_boss_fight = __this->mio_in_boss_fight;

        if (died_recently && died_recently_counter < (wait_time_option?.Value ?? 10) * 60)
        {
            died_recently_counter++;
            if (died_recently_counter >= (wait_time_option?.Value ?? 10) * 60)
            {
                died_recently = false;
                died_recently_counter = -1;
                if (Started_boss_rush && Current_boss_index >= 0)
                {
                    if (!Start_next_boss_rush_boss())
                    {
                        Started_boss_rush = false;
                        Current_boss_index = -1;
                    }
                }
            }
        }

        try
        {
            if (updateAttackUpgrades)
            {
                updateAttackUpgrades = false;
                SetFlagTypeCount(__this, "ATTACK_POWER", attackUpgrades, 5);
            }

            if (updateExtraCoatings)
            {
                updateExtraCoatings = false;
                SetFlagCount(__this, "RESOURCE:EXTRA_SHIELDS", extraCoatings);
            }

            if (updateTrinketSlots)
            {
                updateTrinketSlots = false;
                SetFlagTypeCount(__this, "TRINKET_SLOT_UPGRADE", trinketSlots, 7);
            }

            if (updateUnlock != "")
            {
                bool hasUnlock = false;
                switch (updateUnlock)
                {
                    case "SLASH":
                        {
                            hasUnlock = hasSlash;
                            break;
                        }
                    case "HOOK":
                        {
                            hasUnlock = hasHairpin;
                            break;
                        }
                    case "HIT_RECHARGE":
                        {
                            hasUnlock = hasHarvester;
                            break;
                        }
                    case "BLOCK":
                        {
                            hasUnlock = hasDodge;
                            break;
                        }
                    case "GLIDE":
                        {
                            hasUnlock = hasGlide;
                            break;
                        }
                    case "SPIDER":
                        {
                            hasUnlock = hasStriders;
                            break;
                        }
                    case "ORB_SHOOT":
                        {
                            hasUnlock = hasSlingshot;
                            break;
                        }
                    case "SPIDER_GOO":
                        {
                            hasUnlock = hasFlowingSteps;
                            break;
                        }
                }
                if (hasUnlock)
                {
                    GiveFlag(__this, $"UNLOCK:{updateUnlock}");
                }
                else
                {
                    RemoveFlag(__this, $"UNLOCK:{updateUnlock}");
                }
                updateUnlock = "";
            }
        }
        catch (Exception err)
        {
            LogMessage($"Error editing save: {err.Message}");
        }
    }

    private void PollToggle()
    {
        bool down = menu_keybind?.WasPressed is true;

        // First frame: record the key state without acting on it, so a key
        // already held at startup doesn't register as a fresh press.
        if (!_pollPrimed)
        {
            _pollPrimed = true;
            _keybindWasDown = down;
            return;
        }

        if (down && !_keybindWasDown) _isOpen = !_isOpen;
        _keybindWasDown = down;
    }

    /// <summary>
    /// The game re-asserts cursor visibility every frame, so this must be
    /// called every frame rather than only on change.
    /// </summary>
    private void UpdateCursor()
    {
        try { toggle_mouse_cursor(_isOpen); }
        catch (Exception ex) { LogMessage("[gui] cursor toggle failed: " + ex); }
    }

    private void DrawMenu()
    {
        var pos = new ImVec2 { x = 12f, y = 12f };
        var pivot = new ImVec2 { x = 0f, y = 0f };
        var size = new ImVec2 { x = 150f, y = 700f };

        ImGui__SetNextWindowPos(&pos, Cond_FirstUseEver, &pivot);
        ImGui__SetNextWindowSize(&size, Cond_FirstUseEver);
        ImGui__SetNextWindowCollapsed(false, Cond_Always);
        ImGui__SetNextWindowBgAlpha(0.92f);

        fixed (byte* title = Utf8("Boss Fights"))
        {
            bool open = _isOpen;

            if (ImGui__Begin((sbyte*)title, &open, WindowFlags_NoDocking))
            {
                ImGui__Separator();

                if (health_info_option?.Value is true)
                {
                    Text($"Boss health: {boss_name}");
                    Text($"Current/max: {boss_cur_health:f2}/{boss_max_health:f2}");
                    Text($"Decayed: {boss_decay_health:f2}");
                    Text($"Original max: {boss_init_max_health:f2}");
                    Text($"Last hit damage: {last_hit_amount:f2}");

                    ImGui__Separator();
                }

                if (!Started_boss_rush)
                {
                    foreach (string boss in Boss_Locations.Keys)
                    {
                        if (!AddBossButton(boss))
                        {
                            if (close_menu_option?.Value is true)
                            {
                                open = false;
                            }
                        }
                    }
                    ImGui__Separator();
                }

                Text("Boss rush");
                if (!Started_boss_rush)
                {
                    if (Button("Start boss rush", 120f))
                    {
                        Started_boss_rush = true;
                        Current_boss_rush_order = (string[])Default_boss_rush_order.Clone();
                        if (close_menu_option?.Value is true)
                        {
                            open = false;
                        }
                    }
                    if (Button("Start random boss rush", 120f))
                    {
                        Started_boss_rush = true;
                        Current_boss_rush_order = (string[])Default_boss_rush_order.Clone();

                        Random.Shared.Shuffle(Current_boss_rush_order);

                        while (Current_boss_rush_order[^1] == "Checkpoint")
                        {
                            Current_boss_rush_order = Current_boss_rush_order[..^1];
                        }
                        while (Current_boss_rush_order[0] == "Checkpoint")
                        {
                            Current_boss_rush_order = Current_boss_rush_order[1..];
                        }
                        if (close_menu_option?.Value is true)
                        {
                            open = false;
                        }
                    }
                }

                if (Started_boss_rush && Current_boss_index != -1)
                {
                    Text("Current Boss:");
                    Text(Current_boss_rush_order[Current_boss_index]);

                    if (Current_boss_index < (Current_boss_rush_order.Length - 1))
                    {
                        if (Current_boss_rush_order[Current_boss_index] == "Checkpoint")
                        {
                            if (Button("Start next boss", 120f))
                            {
                                Start_next_boss_rush_boss();
                                if (close_menu_option?.Value is true)
                                {
                                    open = false;
                                }
                            }
                        }
                    }

                    if (Button("Restart current boss", 120f))
                    {
                        RequestBoss(Current_boss_rush_order[Current_boss_index]);
                        if (close_menu_option?.Value is true)
                        {
                            open = false;
                        }
                    }

                    if (Button("End boss rush", 120f))
                    {
                        Started_boss_rush = false;
                        Current_boss_index = -1;
                    }
                }

                ImGui__Separator();

                if (!Started_boss_rush)
                {
                    if (TreeNode("Save editor"))
                    {
                        fixed (int* a = &attackUpgrades)
                        {
                            if (Slider("Attack Upgrades", a, 0, 5)) updateAttackUpgrades = true;
                        }

                        fixed (int* e = &extraCoatings)
                        {
                            if (Slider("Extra Coatings", e, 0, 6)) updateExtraCoatings = true;
                        }

                        fixed (int* t = &trinketSlots)
                        {
                            if (Slider("Mod Extensions", t, 0, 7)) updateTrinketSlots = true;
                        }

                        fixed (bool* a = &hasSlash)
                        {
                            if (Checkbox("Slash", a)) updateUnlock = "SLASH";
                        }

                        fixed (bool* a = &hasHairpin)
                        {
                            if (Checkbox("Hairpin", a)) updateUnlock = "HOOK";
                        }

                        fixed (bool* a = &hasHarvester)
                        {
                            if (Checkbox("Harvester", a)) updateUnlock = "HIT_RECHARGE";
                        }

                        fixed (bool* a = &hasDodge)
                        {
                            if (Checkbox("Dodge", a)) updateUnlock = "BLOCK";
                        }

                        fixed (bool* a = &hasGlide)
                        {
                            if (Checkbox("Glide", a)) updateUnlock = "GLIDE";
                        }

                        fixed (bool* a = &hasStriders)
                        {
                            if (Checkbox("Striders", a)) updateUnlock = "SPIDER";
                        }

                        fixed (bool* a = &hasSlingshot)
                        {
                            if (Checkbox("Slingshot", a)) updateUnlock = "ORB_SHOOT";
                        }

                        fixed (bool* a = &hasFlowingSteps)
                        {
                            if (Checkbox("Flowing Steps", a)) updateUnlock = "SPIDER_GOO";
                        }
                        ImGui__TreePop();
                    }
                }

                ImGui__Separator();

                if (Button("Return to Nexus", 120f)) Nexus_teleport = true;

                if (Button("Close", 120f)) open = false;
            }
            ImGui__End();

            _isOpen = open;
        }
    }

    private void RequestBoss(string name)
    {
        if (name == "Checkpoint")
        {
            Nexus_teleport = true;
            _isOpen = true;
        }
        else
        {
            Boss_refight_step = 0;
            Boss_refight_request = name;
        }
    }

    private bool AddBossButton(string name)
    {
        if (Button(name, 120f))
        {
            RequestBoss(name);
            return false;
        }
        return true;
    }

    private static Vec_float_3 New_camera_pos(Vec_float_3 initial_camera_pos, Vec_float_3 initial_pos, float x, float y)
    {
        float x_cam_dest = initial_camera_pos.x - initial_pos.x + x;
        float y_cam_dest = initial_camera_pos.y - initial_pos.y + y;
        return new Vec_float_3() { Base = new _vec_storage_float_3() { x = x_cam_dest, y = y_cam_dest, z = initial_camera_pos.z } };
    }

    private void Handle_boss_refight(MioGame.Game* game)
    {
        if (Boss_refight_step != -1 && Boss_refight_request != "")
        {

            if (Boss_Locations.ContainsKey(Boss_refight_request))
            {
                switch (Boss_refight_request)
                {
                    // case "AnRa":
                    //     break;
                    default:
                        Handle_boss_refight_general(game);
                        break;
                }
                Boss_refight_step++;
            }
            else
            {
                LogMessage($"Failed to find boss '{Boss_refight_request}'");
                Boss_refight_step = -1;
                Boss_refight_request = "";
            }

            if (Boss_refight_step > 20)
            {
                LogMessage($"Got stuck trying to refight '{Boss_refight_request}'");
                Nexus_teleport = true;
                Boss_refight_step = -1;
                Boss_refight_request = "";
            }
        }
    }

    private void Handle_boss_refight_general(MioGame.Game* game)
    {
        Mio mio = game->mio;
        if (Boss_refight_step != -1 && Boss_refight_request != "")
        {
            BossInfo? boss = Boss_Locations.GetValueOrDefault(Boss_refight_request);
            if (boss != null)
            {
                if (Boss_refight_step == 0)
                {
                    // need to teleport somewhere to ensure a boss arena isn't loaded while we remove the boss flag
                    // for most bosses teleporting to 0,0 works fine, but that's close enough to load the AnRa and Debby arenas so we need to go somewhere else for those
                    // (Debby's arena seems to be loaded from anywhere in the bottom part of the vessel for some reason, so this location is in the top)
                    boss_camera_pos = New_camera_pos(game->game_cam.position, game->mio.loco.initial_position, boss.x, boss.y);
                    if (Boss_refight_request == "Debby" || Boss_refight_request == "AnRa")
                    {
                        mio.move_to(new Vec_float_3() { Base = new _vec_storage_float_3() { x = -134f, y = 2454f, z = 0.0f } });
                    }
                    else
                    {
                        mio.move_to(new Vec_float_3());
                    }
                }
                else if (Boss_refight_step == 1)
                {
                    // For most bosses we just need to remove the save flag to be able to fight the boss again
                    RemoveFlag(game, boss.flag);
                    if (Boss_refight_request == "Debby")
                    {
                        // for Debby we should just need to change Mel's quest state
                        game->save.plotpoints.mel.quest = Plotpoints.Mel.Quest.Captured;
                        game->save.plotpoints.mel.rambo_awoken = false;
                    }
                    if (Boss_refight_request == "Ati" || Boss_refight_request == "Shii")
                    {
                        // Since we could potentially have removed Halyn's voice for the AnRa fight, we should give it back again to fight Ati or Shii
                        var s = Util.StringToMioString("VOICE:HALYN");
                        game->save.acquire(&s);
                    }
                }
                else if (Boss_refight_step == 2)
                {
                    // Debby and AnRa aren't working, and I was just testing whether setting the extra flags we need a second time helped (it didn't)
                    if (Boss_refight_request == "Debby")
                    {
                        game->save.plotpoints.mel.quest = Plotpoints.Mel.Quest.Captured;
                        game->save.plotpoints.mel.rambo_awoken = false;
                    }
                    if (Boss_refight_request == "Debby" || Boss_refight_request == "AnRa")
                    {
                        // for Debby and Anra the previous teleport was in the top of the ship, and teleporting from the top to the bottom causes an extra teleport due to the wheel
                        // so we need to teleport somewhere in the bottom before the actual teleport to the boss arena
                        mio.move_to(new Vec_float_3());
                    }
                }

                else if (Boss_refight_step == 3)
                {
                    mio.move_to(new Vec_float_3() { Base = new _vec_storage_float_3() { x = boss.x, y = boss.y, z = 0.0f } });
                    LogMessage("Moving Mio to Boss arena");
                    if (heal_start_option?.Value is true)
                    {
                        // trying to heal Mio before the fight, but this doesn't seem to work
                        mio.life.health_points = mio.life.max_health_points;
                    }

                }
                else if (Boss_refight_step == 4)
                {
                    if (Boss_refight_request == "AnRa")
                    {
                        RemoveFlag(game, "VOICE:HALYN");
                    }

                    Boss_refight_step = -1;
                    Boss_refight_request = "";
                }
            }
            else
            {
                LogMessage($"Failed to find boss '{Boss_refight_request}'");
                Boss_refight_step = -1;
                Boss_refight_request = "";
            }
        }
    }

    private static void GiveFlag(MioGame.Game* game, string flag)
    {
        var s = Util.StringToMioString(flag);
        game->save.acquire(&s);
    }

    private static bool HasFlag(MioGame.Game* game, string flag)
    {
        MioGame.String s = Util.StringToMioString(flag);
        Save_entry* entry = game->save.peek(&s);
        return entry is not null && entry->flags.HasFlag(Save_entry.Flags.Acquired);
    }

    private static void RemoveFlag(MioGame.Game* game, string flag)
    {
        MioGame.String s = Util.StringToMioString(flag);
        Save_entry* entry = game->save.peek(&s);

        if (entry is not null)
        {
            entry->flags = Save_entry.Flags.None;
        }
    }

    private static int GetFlagCount(MioGame.Game* game, string flag)
    {
        MioGame.String s = Util.StringToMioString(flag);
        Save_entry* entry = game->save.peek(&s);
        if (entry is not null && entry->flags.HasFlag(Save_entry.Flags.Acquired))
        {
            return entry->count;
        }
        return -1;
    }

    private static void SetFlagCount(MioGame.Game* game, string flag, int count)
    {
        MioGame.String s = Util.StringToMioString(flag);
        Save_entry* entry = game->save.peek(&s);
        if (!(entry is not null && entry->flags.HasFlag(Save_entry.Flags.Acquired)))
        {
            GiveFlag(game, flag);
            entry = game->save.peek(&s);
        }
        entry->count = count;
    }

    private static void SetFlagTypeCount(MioGame.Game* game, string flagType, int newCount, int maxCount)
    {
        for (int ii = 0; ii < maxCount; ii++)
        {
            var saveFlag = $"{flagType}:{ii}";
            if (ii < newCount)
            {
                var mioStringFlag = Util.StringToMioString(saveFlag);
                game->save.acquire(&mioStringFlag);
            }
            else
            {
                RemoveFlag(game, saveFlag);
            }
        }
    }

    private static int GetFlagTypeCount(MioGame.Game* game, string flagType, int maxCount)
    {
        int found = 0;
        for (int ii = 0; ii < maxCount; ii++)
        {
            if (HasFlag(game, $"{flagType}:{ii}"))
            {
                found++;
            }
        }
        return found;
    }

    private static byte[] Utf8(string s)
    {
        byte[] b = new byte[Encoding.UTF8.GetByteCount(s) + 1];
        Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0);
        return b;   // trailing 0 from array init
    }

    private static bool Button(string label, float width)
    {
        var size = new ImVec2 { x = width, y = 0f };
        fixed (byte* l = Utf8(label))
            return ImGui__Button((sbyte*)l, &size);
    }

    private static void Text(string s)
    {
        fixed (byte* t = Utf8(s))
            ImGui__TextUnformatted((sbyte*)t, null);
    }

    private bool Slider(string label, int* val, int min, int max)
    {
        Text($"{label}:");
        string id = $"##{label}"; // ImGui labels need to be unique because they're used as ids, but I don't want them appearing. ## in a label hides everything after it, but still uess them for the label
        fixed (byte* l = Utf8(id))
            return ImGui__SliderInt((sbyte*)l, val, min, max, default, ImGuiSliderFlags_NoInput | ImGuiSliderFlags_ClampOnInput | ImGuiSliderFlags_ClampZeroRange);
    }

    private bool Checkbox(string label, bool* val)
    {
        fixed (byte* l = Utf8(label))
            return ImGui__Checkbox((sbyte*)l, val);
    }

    private bool TreeNode(string label)
    {
        fixed (byte* l = Utf8(label))
            return ImGui__TreeNode((sbyte*)l);

    }

}

internal record BossInfo(float x, float y, string flag);