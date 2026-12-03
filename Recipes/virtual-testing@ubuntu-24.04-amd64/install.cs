return await ScriptHost.Run(args, new AptProgramScript(["xvfb", "xauth", "xdotool", "scrot", "openbox", "cage", "wtype", "wlrctl", "grim", "imagemagick"]));
