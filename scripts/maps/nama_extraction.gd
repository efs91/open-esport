@tool
extends "res://scripts/maps/sector_dressing.gd"

const ParkedCar := preload("res://scripts/maps/orion_parked_car.gd")
const QUIVER := preload("res://maps/frontiere01/models/nama_quiver_02.glb")
const SUCCULENT := preload("res://maps/frontiere01/models/nama_succulent.glb")
const GRAVEL := preload("res://maps/frontiere01/textures/dry_gravel_alb_ht.png")
const RUST := Color("#9b5039")
const AMBER := Color("#c69546")
const STEEL := Color("#414a47")
const SAND := Color("#bd9d73")


func _ready() -> void:
	_build_floor()
	_build_processing()
	_build_tanks()
	_build_service_yard()


func _build_floor() -> void:
	var yard := group(self, "Circulation de chantier", Vector3.ZERO)
	var gravel := finish(SAND, GRAVEL)
	var marking := finish(AMBER)
	paving(yard, Vector3(-6, 0.04, 12), Vector2(63, 54), gravel)
	paving(yard, Vector3(0, 0.05, 32), Vector2(8, 31), finish(Color("#9a7958"), GRAVEL))
	paving(yard, Vector3(-23, 0.054, 2), Vector2(35, 7), finish(Color("#9a7958"), GRAVEL))
	for line in range(-13, 46, 8):
		paving(yard, Vector3(0, 0.067, line), Vector2(0.13, 3.7), marking)
	for line in range(-38, -1, 7):
		paving(yard, Vector3(line, 0.067, 2), Vector2(3.2, 0.13), marking)


func _build_processing() -> void:
	var crusher := group(self, "Trémie et convoyeur", Vector3(17, 0, -5))
	var steel := finish(STEEL)
	var yellow := finish(AMBER)
	var rusty := finish(RUST)
	for x in [-4.6, 4.6]:
		for z in [-3.6, 3.6]:
			block(crusher, Vector3(x, 0.54, z), Vector3(1.7, 1.08, 1.7), finish(SAND, CONCRETE))
			block(crusher, Vector3(x, 4.0, z), Vector3(0.58, 8.0, 0.57), yellow)
	for z in [-3.6, 3.6]:
		beam(crusher, Vector3(-4.6, 3.0, z), Vector3(4.6, 7.9, z), 0.13, steel)
		beam(crusher, Vector3(4.6, 3.0, z), Vector3(-4.6, 7.9, z), 0.13, steel)
	barrel(crusher, Vector3(0, 8.45, 0), 1.6, 5.2, 5.0, rusty, false, 8)
	barrel(crusher, Vector3(0, 11.02, 0), 5.3, 5.3, 0.25, yellow, false, 8)
	barrel(crusher, Vector3(0, 11.17, 0), 4.8, 4.8, 0.09, steel, false, 8)
	lettering(crusher, "NAMA  /  EXTRACTION", Vector3(0, 7.79, 4.75))
	var run_start := Vector3(3.0, 9.2, 0)
	var run_end := Vector3(33.0, 5.7, 0)
	for side in [-1, 1]:
		var rail := Vector3(0, 0, side * 0.96)
		beam(crusher, run_start + rail, run_end + rail, 0.20, yellow)
		beam(crusher, run_start + rail + Vector3.DOWN * 0.55,
			run_end + rail + Vector3.DOWN * 0.55, 0.12, steel)
	for i in range(13):
		var middle := run_start.lerp(run_end, i / 12.0)
		beam(crusher, middle + Vector3.FORWARD * 0.88, middle + Vector3.BACK * 0.88, 0.10, steel)
	for x in [9.5, 18.5]:
		for z in [-1.25, 1.25]:
			block(crusher, Vector3(x, 3.77, z), Vector3(0.39, 7.54, 0.39), yellow)


func _build_tanks() -> void:
	var steel := finish(STEEL)
	var yellow := finish(AMBER)
	for offset: Vector3 in [Vector3(-28, 0, -11), Vector3(-28, 0, 12), Vector3(-10, 0, 38)]:
		var cluster := group(self, "Réservoirs de traitement", offset)
		block(cluster, Vector3(0, 0.16, 0), Vector3(9.7, 0.32, 6.3), finish(SAND, CONCRETE))
		for x in [-2.4, 2.4]:
			barrel(cluster, Vector3(x, 2.05, 0), 1.9, 1.9, 3.75, steel, true, 20)
			barrel(cluster, Vector3(x, 4.02, 0), 1.93, 1.63, 0.34, yellow, false, 20)
			beam(cluster, Vector3(x, 4.2, 0), Vector3(x, 4.76, 0), 0.19, finish(RUST))
		beam(cluster, Vector3(-2.4, 4.75, 0), Vector3(2.4, 4.75, 0), 0.19, finish(RUST))


func _build_service_yard() -> void:
	var yard := group(self, "Aire des équipes", Vector3(14, 0, 41))
	paving(yard, Vector3(0, 0.056, 0), Vector2(22, 12), finish(Color("#947f65"), GRAVEL))
	for i in range(5):
		paving(yard, Vector3(-8.9 + i * 4.2, 0.073, 1), Vector2(0.13, 5.7), finish(AMBER))
	for i in [0, 2, 3]:
		var vehicle := ParkedCar.new()
		vehicle.name = "Utilitaire d’extraction"
		vehicle.position = Vector3(-6.9 + 4.2 * i, 0.065, 1)
		vehicle.rotation.y = PI
		yard.add_child(vehicle, true)
		vehicle.build(2 if i != 2 else 1, i + 2)
	for where: Vector3 in [Vector3(-20, 0, -6.5), Vector3(-19, 0, 16), Vector3(14, 0, 21), Vector3(34, 0, 32)]:
		crate(self, where, 1.42)
		crate(self, where + Vector3(1.65, 0, 0.36), 1.16, 0.14)
		block(self, where + Vector3(0.4, 0.45, 1.65), Vector3(2.95, 0.90, 0.68), finish(SAND, CONCRETE))
	for at: Vector3 in [Vector3(-34, 0, 33), Vector3(-38, 0, 21), Vector3(28, 0, 30)]:
		var tree := QUIVER.instantiate() as Node3D
		tree.position = at
		tree.rotation.y = at.x * 0.43
		tree.scale *= 0.83
		add_child(tree)
		for i in range(3):
			var shrub := SUCCULENT.instantiate() as Node3D
			shrub.position = at + Vector3(1.8 * cos(i * 2.1), -0.07, 1.8 * sin(i * 2.1))
			shrub.scale *= 1.3
			add_child(shrub)
