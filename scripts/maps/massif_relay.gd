@tool
extends "res://scripts/maps/sector_dressing.gd"

const STONE := Color("#858789")
const DARK := Color("#303e4d")
const SIGNAL := Color("#7db9c9")
const COPPER := Color("#a37352")


func _ready() -> void:
	_build_relay()
	_build_service_gallery()
	_build_terraces()


func _build_relay() -> void:
	var relay := group(self, "Relais octogonal", Vector3(0, 0, -11))
	paving(relay, Vector3(0, 0.04, 0), Vector2(33, 33), finish(STONE, CONCRETE))
	for i in range(8):
		var heading := TAU * (i + 0.5) / 8.0
		var at := Vector3(cos(heading) * 14.3, 0, sin(heading) * 14.3)
		block(relay, at + Vector3.UP * 2.15, Vector3(1.0, 4.3, 1.0), finish(STONE, CONCRETE))
		barrel(relay, at + Vector3.UP * 0.25, 0.93, 0.82, 0.5, finish(DARK))
	barrel(relay, Vector3(0, 4.37, 0), 16.0, 15.7, 0.63, finish(DARK), true, 8)
	barrel(relay, Vector3(0, 6.05, 0), 10.1, 8.75, 2.72, finish(SIGNAL), false, 16)
	barrel(relay, Vector3(0, 7.72, 0), 9.54, 7.2, 0.7, finish(STONE, CONCRETE), false, 12)
	barrel(relay, Vector3(0, 9.55, 0), 2.2, 1.6, 3.2, finish(DARK))
	for radius in [1.0, 2.4]:
		barrel(relay, Vector3(0, 12.0 + radius * 2.7, 0), radius, 0.20, 0.24, finish(SIGNAL))
	beam(relay, Vector3(0, 11, 0), Vector3(0, 23, 0), 0.20, finish(DARK))
	for side in [-1, 1]:
		beam(relay, Vector3(side * 3.8, 7.8, 0), Vector3(0, 16.0, 0), 0.12, finish(COPPER))
	lettering(relay, "RELAIS CENTRAL", Vector3(0, 4.23, 16.5))
	for at: Vector2 in [Vector2(-7, -5), Vector2(6, 4), Vector2(-4, 8)]:
		block(relay, Vector3(at.x, 0.53, at.y), Vector3(3.35, 1.06, 1.5), finish(DARK))


func _build_service_gallery() -> void:
	for side in [-1, 1]:
		var center := Vector3(side * 31, 0, 5)
		var gallery := group(self, "Galerie de maintenance", center)
		var concrete := finish(STONE, CONCRETE)
		paving(gallery, Vector3(0, 0.045, 0), Vector2(12, 31), finish(DARK, ASPHALT))
		for x in [-5.5, 5.5]:
			for z in [-10.0, 0.0, 10.0]:
				block(gallery, Vector3(x, 2, z), Vector3(1, 4, 0.85), concrete)
		block(gallery, Vector3(0, 4.03, 0), Vector3(12.5, 0.54, 30), concrete)
		for z in [-10.5, 0.0, 10.5]:
			block(gallery, Vector3(4.05 * side, 1.12, z), Vector3(2.15, 2.25, 3.95), finish(DARK))
		for z in [-7.3, 7.3]:
			block(gallery, Vector3(-4.3 * side, 0.56, z), Vector3(1.0, 1.12, 2.4), finish(COPPER))


func _build_terraces() -> void:
	var concrete := finish(STONE, CONCRETE)
	var deck := finish(DARK)
	for at: Vector3 in [Vector3(-27, 0, -29), Vector3(30, 0, 27)]:
		block(self, at + Vector3.UP * 1.3, Vector3(15, 2.6, 11), concrete)
		ramp(self, at + Vector3(-16.5, 0.035, 0), at + Vector3(-7.3, 2.6, 0), 4.0, deck)
		block(self, at + Vector3(0, 3.1, -5.2), Vector3(15, 1.0, 0.45), deck)
		crate(self, at + Vector3(2, 2.6, 2.0), 1.5)
		crate(self, at + Vector3(4.1, 2.6, 2.1), 1.23)
	for at: Vector3 in [Vector3(-49, 0, -14), Vector3(16, 0, 31), Vector3(39, 0, -25)]:
		block(self, at + Vector3.UP * 0.6, Vector3(4.15, 1.2, 1.42), concrete)
	paving(self, Vector3(0, 0.052, 24), Vector2(9.0, 37.0), finish(STONE, CONCRETE))
	paving(self, Vector3(-23, 0.052, 10), Vector2(39.0, 4.1), finish(STONE, CONCRETE))
