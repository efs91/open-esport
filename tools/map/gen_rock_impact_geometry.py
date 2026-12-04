"""Index client des rochers de Frontier : dimensions des proxies et transformations des modèles.

À relancer après place_vegetation.py. Les triangles restent dans les GLB existants.
Aucune modification du monde serveur.
"""
import array
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "maps/frontiere01/data"


def main():
    manifest = json.loads((DATA / "manifest.json").read_text())
    dimensions = json.loads((Path(__file__).parent / "models.json").read_text())
    models = []
    for model in manifest:
        name = model["glb"]
        if not any(part in name for part in ("rock", "stone", "cliff", "boulder", "pebble")):
            continue
        transforms = array.array("f")
        transforms.frombytes((DATA / f'inst_{model["id"]}.bin').read_bytes())
        if sys.byteorder != "little":
            transforms.byteswap()
        assert len(transforms) % 12 == 0
        models.append({"model": name, "size": dimensions[name],
                       "instances": [round(v, 6) for v in transforms]})
    destination = DATA / "rock_impact_geometry.json"
    destination.write_text(json.dumps(models, separators=(",", ":")), encoding="utf-8")
    print(f"{len(models)} modèles, {sum(len(m['instances']) // 12 for m in models)} instances, {destination.stat().st_size // 1024} Ko")


if __name__ == "__main__":
    main()
