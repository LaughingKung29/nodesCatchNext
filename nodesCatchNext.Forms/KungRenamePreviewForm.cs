using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using nodesCatchNext.Mode;

namespace nodesCatchNext.Forms;

/// <summary>重命名预览：拟新名可手改（手改自动锁定），可勾选应用范围。</summary>
public class KungRenamePreviewForm : Form
{
	private readonly DataGridView grid;
	private readonly List<VmessItem> nodes;

	public KungRenamePreviewForm(List<VmessItem> nodes)
	{
		this.nodes = nodes;
		Text = "重命名预览（确认后才应用，手改的新名会自动锁定）";
		Width = 980;
		Height = 620;
		StartPosition = FormStartPosition.CenterParent;

		grid = new DataGridView
		{
			Dock = DockStyle.Fill,
			AllowUserToAddRows = false,
			AllowUserToDeleteRows = false,
			RowHeadersVisible = false,
			SelectionMode = DataGridViewSelectionMode.FullRowSelect,
			AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
		};
		grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "apply", HeaderText = "应用", FillWeight = 8 });
		grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "original", HeaderText = "原名", ReadOnly = true, FillWeight = 30 });
		grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "exit", HeaderText = "实测出口", ReadOnly = true, FillWeight = 24 });
		grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "proposed", HeaderText = "拟新名（可改）", FillWeight = 30 });
		grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "locked", HeaderText = "锁定", FillWeight = 8 });

		foreach (VmessItem n in nodes)
		{
			string exit = string.IsNullOrEmpty(n.exitCountry)
				? (n.exitStatus ?? "未测")
				: n.exitCountry + " / " + (n.exitProvider ?? "");
			int row = grid.Rows.Add(
				!string.IsNullOrEmpty(n.proposedName),
				n.originalName ?? n.remarks,
				exit,
				n.proposedName ?? "",
				n.nameLocked);
			grid.Rows[row].Tag = n;
			if (string.IsNullOrEmpty(n.proposedName))
				grid.Rows[row].DefaultCellStyle.BackColor = Color.LightYellow;
		}

		Button btnOk = new Button { Text = "应用勾选项", Width = 120, Height = 32 };
		Button btnCancel = new Button { Text = "取消", Width = 90, Height = 32 };
		btnOk.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
		btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

		FlowLayoutPanel panel = new FlowLayoutPanel
		{
			Dock = DockStyle.Bottom,
			Height = 44,
			FlowDirection = FlowDirection.RightToLeft,
			Padding = new Padding(6)
		};
		panel.Controls.Add(btnOk);
		panel.Controls.Add(btnCancel);

		Controls.Add(grid);
		Controls.Add(panel);
	}

	/// <summary>把预览结果写回节点：返回实际改名数量。调用前应备份旧名以便撤销。</summary>
	public int ApplyToNodes()
	{
		grid.EndEdit();
		int changed = 0;
		foreach (DataGridViewRow row in grid.Rows)
		{
			VmessItem n = row.Tag as VmessItem;
			if (n == null) continue;
			bool apply = Convert.ToBoolean(row.Cells["apply"].Value ?? false);
			bool locked = Convert.ToBoolean(row.Cells["locked"].Value ?? false);
			string proposed = Convert.ToString(row.Cells["proposed"].Value ?? "").Trim();
			n.nameLocked = locked;
			if (!apply || locked || string.IsNullOrEmpty(proposed))
				continue;
			if (!string.Equals(n.proposedName, proposed, StringComparison.Ordinal))
				n.nameLocked = true; // 手改自动锁定
			n.proposedName = proposed;
			if (!string.Equals(n.remarks, proposed, StringComparison.Ordinal))
			{
				n.remarks = proposed;
				changed++;
			}
		}
		return changed;
	}
}
