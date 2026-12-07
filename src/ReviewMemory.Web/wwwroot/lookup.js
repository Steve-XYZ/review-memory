const form = document.querySelector(".lookup");
const button = document.querySelector("#lookup-submit");
const status = document.querySelector("#lookup-status");

form.addEventListener("submit", () => {
    button.disabled = true;
    button.textContent = "Looking up…";
    status.textContent = "Looking up the pull request.";
});

window.addEventListener("pageshow", () => {
    button.disabled = false;
    button.textContent = "Find discussions";
    status.textContent = "";
});
