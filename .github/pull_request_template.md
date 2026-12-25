## Summary
Briefly describe the change and which Magnetar module(s) it touches.

## Checklist
- [ ] `dotnet build Magnetar.slnx -c Release` succeeds with **0 warnings / 0 errors**
- [ ] `dotnet test Magnetar.slnx -c Release` passes all tests (including zero-allocation checks)
- [ ] Any GPU/Vulkan changes are tested with **`VK_LAYER_KHRONOS_validation`** enabled (0 validation errors)
- [ ] Any new shader compiles with **`slangc`** and passes **`spirv-val`**
- [ ] Hot-path loops remain allocation-free (no LINQ/closures/boxing inside `ForEach` / render loop)
