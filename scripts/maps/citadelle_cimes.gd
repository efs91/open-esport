@tool
extends "res://scripts/maps/sector_dressing.gd"

const GRANITE := Color("#89969f")
const STEEL := Color("#344650")
const WHITE := Color("#cbd7dc")
const RED := Color("#934941")


func _ready() -> void:
	_build_walls()
	_build_beacon()
	_build_barracks()


func _build_walls() -> void:
	var walls := group(self, "Remparts et portes", Vector3.ZERO)
	var stone := finish(GRANITE, ROCK)
	var top := finish(WHITE, CONCRETE)
	paving(walls, Vector3(0, 0.045, 0), Vector2(59, 52), finish(GRANITE, CONCRETE))
	for edge: Vector3 in [Vector3(0, 0.046, -37), Vector3(0, 0.046, 37)]:
		paving(walls, edge, Vector2(7.7, 22.0), top)
	for edge: Vector3 in [Vector3(-38, 0.046, 0), Vector3(38, 0.046, 0)]:
		paving(walls, edge, Vector2(19.2, 7.6), top)
	for side in [-1, 1]:
		for x in [-18.65, 18.65]:
			var z: float = side * 29.0
			block(walls, Vector3(x, 2.45, z), Vector3(25.0, 4.9, 2.3), stone)
			block(walls, Vector3(x, 5.03, z), Vector3(25.1, 0.28, 2.55), top)
			for tile in range(6):
				block(walls, Vector3(x - 10.1 + tile * 4.0, 5.44, z), Vector3(1.40, 0.57, 2.45), stone)
		for z in [-17.15, 17.15]:
			var x: float = side * 32.0
			block(walls, Vector3(x, 2.25, z), Vector3(2.35, 4.5, 23.8), stone)
			block(walls, Vector3(x, 4.62, z), Vector3(2.58, 0.24, 23.8), top)
		_gate(walls, Vector3(0, 0, side * 29.0), Vector3.ZERO, "PORTE DES CIMES" if side < 0 else "")
		_gate(walls, Vector3(side * 32.0, 0, 0), Vector3(0, PI * 0.5, 0), "")
	for x in [-31.0, 31.0]:
		for z in [-28.0, 28.0]:
			var corner := group(walls, "Bastion", Vector3(x, 0, z))
			barrel(corner, Vector3(0, 2.9, 0), 3.8, 3.45, 5.8, stone, true, 8)
			barrel(corner, Vector3(0, 5.9, 0), 3.68, 3.70, 0.25, top, false, 8)
			beam(corner, Vector3(0, 6, 0), Vector3(0, 8.6, 0), 0.075, finish(STEEL))
			block(corner, Vector3(0.55, 8.2, 0), Vector3(1.0, 0.67, 0.07), finish(RED), false)


func _gate(parent: Node3D, at: Vector3, angle: Vector3, words: String) -> void:
	var gate := group(parent, "Porte", at)
	gate.rotation = angle
	var stone := finish(GRANITE, ROCK)
	for x in [-5.55, 5.55]:
		block(gate, Vector3(x, 2.98, 0), Vector3(1.84, 5.96, 3.3), stone)
		block(gate, Vector3(x, 3.12, -1.72), Vector3(0.36, 1.4, 0.13), finish(RED), false)
	block(gate, Vector3(0, 5.28, 0), Vector3(10.24, 1.35, 3.25), stone)
	block(gate, Vector3(0, 6.05, 0), Vector3(13.45, 0.25, 3.57), finish(WHITE, CONCRETE))
	if not words.is_empty():
		lettering(gate, words, Vector3(0, 5.40, -1.69), PI, 0.012)


func _build_beacon() -> void:
	var beacon := group(self, "Tour des transmissions", Vector3(-14.1, 0, -13))
	var stone := finish(GRANITE, ROCK)
	var steel := finish(STEEL)
	barrel(beacon, Vector3(0, 0.47, 0), 4.0, 4.0, 0.94, stone, true, 8)
	barrel(beacon, Vector3(0, 3.5, 0), 2.5, 2.12, 6.3, stone, true, 8)
	barrel(beacon, Vector3(0, 7.15, 0), 2.72, 2.7, 0.45, steel, false, 8)
	barrel(beacon, Vector3(0, 8.14, 0), 1.98, 1.81, 1.60, finish(Color("#668692")), false, 8)
	barrel(beacon, Vector3(0, 9.43, 0), 2.37, 1.13, 1.03, finish(WHITE), false, 8)
	beam(beacon, Vector3(0, 9.55, 0), Vector3(0, 20.25, 0), 0.18, steel)
	for i in range(3):
		var heading := i * TAU / 3.0
		var off := Vector3(cos(heading), 0, sin(heading))
		beam(beacon, off * 1.95 + Vector3.UP * 8.8, Vector3.UP * 15.0, 0.09, steel)
		var panel := block(beacon, off * 0.88 + Vector3.UP * 17.75, Vector3(0.56, 1.96, 0.23),
			finish(WHITE), false)
		panel.rotation.y = -heading
	barrel(beacon, Vector3(0, 20.3, 0), 0.19, 0.17, 0.34, finish(RED))


func _build_barracks() -> void:
	var stone := finish(GRANITE, ROCK)
	for data in [[Vector3(-19, 0, 14), PI * 0.5, "ABRI DE GARDE"],
		[Vector3(19, 0, -15), -PI * 0.5, "ATELIER RADIO"]]:
		var hut := group(self, data[2], data[0])
		hut.rotation.y = data[1]
		for x in [-4.5, 4.5]:
			block(hut, Vector3(x, 1.55, 0), Vector3(0.73, 3.1, 10.7), stone)
			block(hut, Vector3(x * 0.71, 1.55, 5.2), Vector3(2.65, 3.1, 0.7), stone)
		block(hut, Vector3(0, 1.55, -5.2), Vector3(9.4, 3.1, 0.7), stone)
		block(hut, Vector3(0, 2.97, 5.2), Vector3(9.4, 0.4, 0.78), stone)
		roof_pair(hut, 5.03, 11.6, 3.18, 2.06, finish(Color("#526670")))
		roof_pair(hut, 5.03, 11.6, 3.40, 2.06, finish(WHITE, CONCRETE))
		lettering(hut, data[2], Vector3(0, 2.75, 5.65), 0.0, 0.008)
		crate(hut, Vector3(2.95, 0, -2.35), 1.18)
	for point: Vector3 in [Vector3(14, 0, 12), Vector3(-10, 0, 20), Vector3(23, 0, 20)]:
		block(self, point + Vector3.UP * 0.52, Vector3(3.9, 1.04, 1.2), stone)
	for point: Vector3 in [Vector3(36, 0, -20), Vector3(18, 0, -23), Vector3(-21, 0, 22)]:
		crate(self, point, 1.36)
		crate(self, point + Vector3(1.74, 0, 0.3), 1.06)
