function colorCell(cell, status) {
    if (status === 1) cell.style.background = "lightgreen";
    else if (status === -1) cell.style.background = "lightcoral";
    else cell.style.background = "";
}