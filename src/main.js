"use strict";
const menuButton = document.querySelector(".menu-toggle");
const menu = document.getElementById("nav-links");
if (menuButton && menu) {
  function closeMenu() {
    menu.classList.remove("is-open");
    menuButton.setAttribute("aria-expanded", "false");
  }
  menuButton.addEventListener("click", () => {
    const isOpen = menu.classList.toggle("is-open");
    menuButton.setAttribute("aria-expanded", String(isOpen));
  });
  menu.querySelectorAll("a").forEach(link => link.addEventListener("click", closeMenu));
  document.addEventListener("keydown", event => {
    if (event.key === "Escape") closeMenu();
  });
}
const year = document.getElementById("year");
if (year) year.textContent = String(new Date().getFullYear());
