// Compile-only regression: Apple's legacy Point may already be present through
// the Unity/Xcode precompiled header before our native source is compiled.
struct Point { short v, h; };
#include "../Runtime/Plugins/Source/papertoworld.cpp"
