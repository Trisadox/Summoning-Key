deadair_camera()
{
    self endon("disconnect");
    level endon("intermission");
    fov = GetDvarInt("deadair_fov");
    if (fov < 65 || fov > 120)
        return;
    self waittill("spawned_player");
    // Let the stock spawn camera finish before applying the solo settings.
    wait 0.4;
    players = get_players();
    if (players.size != 1)
        return;
    self SetClientDvars("cg_fov", fov, "cg_fovScale", 1);
    self thread deadair_reset_viewmodel();

    // Keep the sleeve and magazine handoffs below the frame without zooming the world.
    wide = (fov - 65) / 45.0;
    previous = -1;
    for (;;)
    {
        hip = 1 - self PlayerADS();
        if (hip != previous)
        {
            self SetClientDvars("cg_gun_x", -4.5 * wide * hip, "cg_gun_z", -1.0 * wide * hip);
            previous = hip;
        }
        wait 0.05;
    }
}

deadair_reset_viewmodel()
{
    self endon("disconnect");
    level waittill("intermission");
    self SetClientDvars("cg_gun_x", "0", "cg_gun_z", "0");
}
