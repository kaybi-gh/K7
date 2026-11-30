window.K7Design = {
    scrollToId: function (id) {
        this.scrollCatalog(id);
    },

    scrollCatalog: function (id) {
        var attempts = 0;
        var tick = function () {
            var root = document.querySelector(".ds-content");
            if (!root)
                return;

            if (!id) {
                root.scrollTop = 0;
                return;
            }

            var el = document.getElementById(id);
            if (!el) {
                attempts += 1;
                if (attempts < 30)
                    requestAnimationFrame(tick);
                else
                    root.scrollTop = 0;
                return;
            }

            var top = el.getBoundingClientRect().top - root.getBoundingClientRect().top + root.scrollTop - 16;
            root.scrollTop = top < 0 ? 0 : top;
        };

        requestAnimationFrame(tick);
    },

    watchNav: function () {
        if (window.K7Design._navWatch)
            return;
        window.K7Design._navWatch = true;

        document.addEventListener("click", function (event) {
            var link = event.target.closest(".ds-nav a");
            if (!link)
                return;

            var href = link.getAttribute("href") || "";
            var hash = href.indexOf("#");
            var id = hash >= 0 ? decodeURIComponent(href.slice(hash + 1)) : "";
            var path = hash >= 0 ? href.slice(0, hash) : href;
            var here = location.pathname.length > 1 ? location.pathname.replace(/\/$/, "") : location.pathname;
            var target = path.length > 1 ? path.replace(/\/$/, "") : path;
            if (target !== here)
                return;

            window.K7Design.scrollCatalog(id);
        });
    }
};
