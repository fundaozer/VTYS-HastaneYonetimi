// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Şifre alanlarındaki göz butonu: basınca şifre görünür, tekrar basınca gizlenir.
// Butonun, şifre kutusuyla aynı input-group içinde olması yeterli (class="sifre-goster").
document.addEventListener('click', function (e) {
    var buton = e.target.closest('.sifre-goster');
    if (!buton) return;
    var kutu = buton.parentElement.querySelector('input');
    kutu.type = kutu.type === 'password' ? 'text' : 'password';
    var gizli = kutu.type === 'password';
    var yazi = gizli ? 'Şifreyi göster' : 'Şifreyi gizle';
    buton.setAttribute('aria-label', yazi);
    buton.setAttribute('title', yazi);
    buton.setAttribute('aria-pressed', gizli ? 'false' : 'true');
    buton.querySelector('use').setAttribute('href', gizli ? '#i-goz-kapali' : '#i-goz');
});
