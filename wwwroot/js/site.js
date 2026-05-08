//javascript controls for the sidebar toggle button.
const toggler = document.querySelector(".btn");
const sidebar = document.querySelector("#sidebar");
const main = document.querySelector(".main");

toggler.addEventListener("click", function () {
    sidebar.classList.toggle("collapsed");
    main.classList.toggle("expanded");
});