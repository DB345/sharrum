// GDExtension entry point: registers SharrumSim with Godot.
#include <gdextension_interface.h>

#include <godot_cpp/core/class_db.hpp>
#include <godot_cpp/core/defs.hpp>
#include <godot_cpp/godot.hpp>

#include "sharrum_sim.h"

using namespace godot;

static void initialize_sharrum(ModuleInitializationLevel level) {
    if (level != MODULE_INITIALIZATION_LEVEL_SCENE) return;
    GDREGISTER_CLASS(SharrumSim);
}

static void uninitialize_sharrum(ModuleInitializationLevel level) {
    (void)level;
}

extern "C" {
GDExtensionBool GDE_EXPORT sharrum_library_init(GDExtensionInterfaceGetProcAddress get_proc_address,
                                                const GDExtensionClassLibraryPtr library,
                                                GDExtensionInitialization *initialization) {
    GDExtensionBinding::InitObject init(get_proc_address, library, initialization);
    init.register_initializer(initialize_sharrum);
    init.register_terminator(uninitialize_sharrum);
    init.set_minimum_library_initialization_level(MODULE_INITIALIZATION_LEVEL_SCENE);
    return init.init();
}
}
