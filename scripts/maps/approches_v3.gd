@tool
extends "res://scripts/maps/sector_dressing.gd"


func dress(index: int) -> void:
	match index:
		2:
			_nama_stop()
		3:
			_relay_stop()
		4:
			_alpine_stop()


func _nama_stop() -> void:
	var ochre := finish(Color("#b98c56"))
	var steel := finish(Color("#535553"))
	for x in [-4.9, 4.9]:
		for z in [-2.9, 2.9]:
			block(self, Vector3(x, 1.54, z), Vector3(0.35, 3.08, 0.38), ochre)
	block(self, Vector3(0, 3.22, 0), Vector3(11.0, 0.29, 7.25), steel)
	crate(self, Vector3(-4.0, 0.10, -1.5), 1.35)
	crate(self, Vector3(3.8, 0.10, 1.45), 1.28)
	for x in [-4.58, 4.58]:
		beam(self, Vector3(x, 2.84, -2.95), Vector3(x, 1.90, 2.95), 0.065, ochre)


func _relay_stop() -> void:
	var grey := finish(Color("#8d9599"), CONCRETE)
	var blue := finish(Color("#3a657a"))
	for x in [-5.7, 5.7]:
		block(self, Vector3(x, 0.68, 0), Vector3(2.35, 1.36, 5.4), grey)
		for z in [-1.8, 1.8]:
			block(self, Vector3(x, 1.58, z), Vector3(1.9, 0.12, 0.30), blue, false)
	beam(self, Vector3(-6.6, 0.1, -3.1), Vector3(-6.6, 3.4, -3.1), 0.10, blue)
	lettering(self, "PALIER TECHNIQUE", Vector3(0, 2.15, -3.65), 0.0, 0.009)
	crate(self, Vector3(4.1, 0.10, -3.0), 1.15)


func _alpine_stop() -> void:
	var refuge := group(self, "Refuge", Vector3(0, 0, 0))
	var stone := finish(Color("#818f97"), ROCK)
	for x in [-3.8, 3.8]:
		block(refuge, Vector3(x, 1.45, 0), Vector3(0.55, 2.9, 7.30), stone)
		for z in [-3.6, 3.6]:
			block(refuge, Vector3(x * 0.81, 1.44, z), Vector3(1.95, 2.9, 0.53), stone)
	for z in [-3.6, 3.6]:
		block(refuge, Vector3(0, 2.85, z), Vector3(8.08, 0.36, 0.66), stone)
	roof_pair(refuge, 4.27, 8.4, 3.0, 1.54, finish(Color("#cad5d8"), CONCRETE))
	lettering(refuge, "REFUGE", Vector3(0, 2.9, 3.95), 0, 0.008)
	crate(refuge, Vector3(2.73, 0.10, 1.29), 1.15)
