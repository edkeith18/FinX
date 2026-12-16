 // File inputs handle native drops. Suppress navigation everywhere else.
for (const eventName of ["dragover", "drop"]) {
    document.addEventListener(eventName, event => {
        if (!event.dataTransfer.types.includes("Files")) return;
        if (!event.target.matches("input[type=file]:enabled")) {
            event.preventDefault();
            event.dataTransfer.dropEffect = "none";
        }
    });
}
document.addEventListener("dragenter", event => {
    if (event.dataTransfer.types.includes("Files"))
        event.target.closest(".frame:not(.working)")?.classList.add("drag");
});
for (const name of ["dragleave", "drop"]) {
    document.addEventListener(name, event => event.target.closest(".frame")?.classList.remove("drag"));
}
