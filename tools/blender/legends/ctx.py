# Prefixe des scripts : contexte de fenetre pour les operateurs (import/export glTF) lances depuis le serveur MCP.
import bpy
def ctx():
    w = bpy.context.window_manager.windows[0]
    a = next((a for a in w.screen.areas if a.type == 'VIEW_3D'), w.screen.areas[0])
    r = next(r for r in a.regions if r.type == 'WINDOW')
    return bpy.context.temp_override(window=w, screen=w.screen, area=a, region=r)
